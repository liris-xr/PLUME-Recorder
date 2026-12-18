using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using PLUME.Core.Settings;
using PLUME.Core.Utils;
using ProtoBurst;
using ProtoBurst.Packages.ProtoBurst.Runtime;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.Scripting;

namespace PLUME.Core.Recorder.Module.Frame
{
    /// <summary>
    /// The frame recorder is responsible for recording data associated with Unity frames: it steps its
    /// <see cref="FrameStepper"/> from the player loop, and serializes the frames it queues on its own thread.
    /// </summary>
    [Preserve]
    internal sealed class FrameRecorderModule : IRecorderModule
    {
        private FrameStepper _stepper;

        /// <inheritdoc cref="FrameStepper.MainThreadTicks"/>
        internal long MainThreadTicks => _stepper.MainThreadTicks;

        private Thread _serializationThread;
        private volatile bool _shouldSerialize; // Read by the serialization thread.

        // Frames waiting for serialization: beyond, recording waits for the serialization thread rather than growing
        // until out of memory.
        private const int MaxQueuedFrames = 1024;

        private BlockingCollection<FrameInfo> _frameQueue;

        void IRecorderModule.Create(RecorderContext ctx)
        {
            _frameQueue = new BlockingCollection<FrameInfo>(new ConcurrentQueue<FrameInfo>(), MaxQueuedFrames);

            var settings = ctx.SettingsProvider.GetOrCreate<FrameRecorderModuleSettings>();
            _stepper = new FrameStepper(ctx, _frameQueue, () => ctx.CurrentRecord.Time,
                settings.UpdateRate > 0 ? (ulong)(1_000_000_000 / settings.UpdateRate) : 0,
                (ulong)(settings.KeyframeInterval * 1_000_000_000), settings.MaxKeyframeShare);

            PlayerLoopUtils.InjectEarlyUpdate<RecorderEarlyUpdate>(() =>
                _stepper.EarlyUpdate((ulong)(Time.unscaledDeltaTime * 1_000_000_000)));
            PlayerLoopUtils.InjectPreUpdate<RecorderPreUpdate>(_stepper.PreUpdate);
            PlayerLoopUtils.InjectUpdate<RecorderUpdate>(_stepper.Update);
            PlayerLoopUtils.InjectPreLateUpdate<RecorderPreLateUpdate>(_stepper.PreLateUpdate);
            PlayerLoopUtils.InjectPostLateUpdate<RecorderPostLateUpdate>(() =>
                _stepper.PostLateUpdate(Time.frameCount));
        }

        void IRecorderModule.Destroy(RecorderContext ctx)
        {
            _frameQueue.Dispose();
        }

        void IRecorderModule.Awake(RecorderContext ctx)
        {
        }

        void IRecorderModule.StartRecording(RecorderContext ctx)
        {
            _stepper.StartRecording();
            _shouldSerialize = true;

            _serializationThread = new Thread(() => SerializeFrameLoop(ctx, ctx.CurrentRecord))
            {
                Name = "FrameRecorderModule.SerializeThread",
                IsBackground = false
            };

            _serializationThread.Start();
        }

        void IRecorderModule.StopRecording(RecorderContext ctx)
        {
            _shouldSerialize = false;
            _serializationThread?.Join();
            _serializationThread = null;

            // Frames left behind by a failed serialization must not leak into the next recording.
            while (_frameQueue.TryTake(out _))
            {
            }

            foreach (var module in _stepper.Modules)
            {
                try
                {
                    module.DisposePendingFrameData();
                }
                catch (Exception e)
                {
                    ctx.Faults.Disable(module, nameof(IFrameDataRecorderModule.DisposePendingFrameData), e);
                }
            }
        }

        // Blocks until the queued frames are serialized, when the recording cannot wait, e.g. the application quits.
        internal void CompleteSerialization()
        {
            _shouldSerialize = false;
            _serializationThread?.Join();
        }

        internal async Task CompleteSerializationAsync()
        {
            _shouldSerialize = false;

            if (_serializationThread == null)
                return;

            var remainingFramesCount = _frameQueue.Count;
            if (remainingFramesCount > 0)
                Logger.Log($"{remainingFramesCount} frames left in the queue to serialize.");

            await Task.Run(_serializationThread.Join);
        }

        /// <summary>Records the changes made since the last recorded frame, when the recording stops.</summary>
        internal void PushFinalFrame() => _stepper.PushFinalFrame(Time.frameCount);

        internal void SerializeFrameLoop(RecorderContext ctx, Record record)
        {
            Profiler.BeginThreadProfiling("PLUME", "FrameRecorderModule.SerializeThread");

            // This buffer is reused for each frame.
            var frameDataRawBytes = new NativeList<byte>(Allocator.Persistent);
            var frameDataWriter = new FrameDataWriter(Allocator.Persistent);

            var frameSampleTypeUrl = SampleTypeUrl.Alloc(Sample.ProtoBurst.Unity.Frame.TypeUrl, Allocator.Persistent);

            try
            {
                while (_shouldSerialize || _frameQueue.Count > 0)
                {
                    // Waits for a frame rather than spinning, checking periodically whether serialization ends.
                    if (!_frameQueue.TryTake(out var frame, 10))
                        continue;

                    // A frame that fails to serialize is dropped: the thread must survive to serialize the next ones.
                    try
                    {
                        SerializeFrame(frame, ctx, record, ref frameDataRawBytes, frameDataWriter, frameSampleTypeUrl);
                    }
                    catch (Exception e)
                    {
                        ErrorReporter.Report($"{nameof(FrameRecorderModule)}.{nameof(SerializeFrame)}",
                            "Failed to serialize a frame. The frame is dropped from the record.", e);
                    }
                }
            }
            finally
            {
                frameSampleTypeUrl.Dispose();
                frameDataRawBytes.Dispose();
                frameDataWriter.Dispose();
                Profiler.EndThreadProfiling();
            }
        }

        private void SerializeFrame(FrameInfo frame, RecorderContext ctx, Record record,
            ref NativeList<byte> frameDataRawBytes, FrameDataWriter frameDataWriter, SampleTypeUrl frameSampleTypeUrl)
        {
            frameDataRawBytes.Clear();
            frameDataWriter.Clear();

            // ReSharper disable once LoopCanBeConvertedToQuery
            foreach (var module in _stepper.Modules)
            {
                if (ctx.Faults.IsDisabled(module))
                    continue;

                try
                {
                    module.SerializeFrameData(frame, frameDataWriter);
                }
                catch (Exception e)
                {
                    ctx.Faults.Disable(module, nameof(IFrameDataRecorderModule.SerializeFrameData), e);
                }
            }

            RecordFrame(record, frame, frameDataWriter, frameSampleTypeUrl, ref frameDataRawBytes);
        }

        /// <summary>
        /// Records the frame sample holding the data the modules wrote, written whole, as the record stores it, into the
        /// buffer: the data is copied once, from the sections.
        /// </summary>
        /// <param name="buffer">Reused from frame to frame.</param>
        internal static void RecordFrame(Record record, FrameInfo frame, FrameDataWriter frameDataWriter,
            SampleTypeUrl frameSampleTypeUrl, ref NativeList<byte> buffer)
        {
            var typeUrlBytes = frameSampleTypeUrl.AsArray();
            var frameSize = Sample.ProtoBurst.Unity.Frame.ComputeSize(frame.FrameNumber, frameDataWriter.Length,
                frame.IsKeyframe, frame.IsSnapshot);
            var size = Record.SampleSize(frame.Timestamp, typeUrlBytes.Length, frameSize);

            buffer.Clear();
            if (buffer.Capacity < size)
                buffer.SetCapacity(size);

            var writer = new BufferWriter(buffer);
            Record.WriteSampleHeader(ref writer, frame.Timestamp, ref typeUrlBytes, frameSize);
            Sample.ProtoBurst.Unity.Frame.WriteHeader(ref writer, frame.FrameNumber);
            frameDataWriter.WriteTo(ref writer);
            Sample.ProtoBurst.Unity.Frame.WriteTrailer(ref writer, frame.IsKeyframe, frame.IsSnapshot);

            record.RecordTimestampedSampleBytes(buffer.AsArray().AsReadOnlySpan(), frame.Timestamp);
        }
    }
}