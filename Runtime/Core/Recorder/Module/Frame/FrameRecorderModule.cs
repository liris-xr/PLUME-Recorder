using System;
using System.Collections.Concurrent;
using System.Linq;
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
    /// The frame recorder is responsible for recording data associated with Unity frames.
    /// </summary>
    [Preserve]
    internal sealed class FrameRecorderModule : IRecorderModule
    {
        private IFrameDataRecorderModule[] _frameDataRecorderModules;

        private Thread _serializationThread;
        private volatile bool _shouldSerialize; // Read by the serialization thread.

        // Frames waiting for serialization: beyond, recording waits for the serialization thread rather than growing
        // until out of memory.
        private const int MaxQueuedFrames = 1024;

        private BlockingCollection<FrameInfo> _frameQueue;

        private ulong _updateInterval; // in nanoseconds, 0 to record every frame
        private ulong _keyframeInterval; // in nanoseconds, 0 for no keyframe
        private float _maxKeyframeShare;
        private ulong _nextKeyframeTime; // in nanoseconds
        private ulong _nextUpdateTime; // in nanoseconds
        private int _lastPushedFrame;

        private ulong _lastUpdateTime; // in nanoseconds
        private ulong _deltaTime; // in nanoseconds
        private bool _shouldRunUpdate;

        void IRecorderModule.Create(RecorderContext ctx)
        {
            _frameQueue = new BlockingCollection<FrameInfo>(new ConcurrentQueue<FrameInfo>(), MaxQueuedFrames);
            _frameDataRecorderModules = ctx.Modules.OfType<IFrameDataRecorderModule>()
                .OrderBy(module => module is IUnbundledAssetRecorderModule).ToArray();

            var settings = ctx.SettingsProvider.GetOrCreate<FrameRecorderModuleSettings>();
            _updateInterval = settings.UpdateRate > 0 ? (ulong)(1_000_000_000 / settings.UpdateRate) : 0;
            _keyframeInterval = (ulong)(settings.KeyframeInterval * 1_000_000_000);
            _maxKeyframeShare = settings.MaxKeyframeShare;

            PlayerLoopUtils.InjectEarlyUpdate<RecorderEarlyUpdate>(() => EarlyUpdate(ctx));
            PlayerLoopUtils.InjectPreUpdate<RecorderPreUpdate>(() => PreUpdate(ctx));
            PlayerLoopUtils.InjectUpdate<RecorderUpdate>(() => Update(ctx));
            PlayerLoopUtils.InjectPreLateUpdate<RecorderPreLateUpdate>(() => PreLateUpdate(ctx));
            PlayerLoopUtils.InjectPostLateUpdate<RecorderPostLateUpdate>(() => PostLateUpdate(ctx));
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
            // Each record has its own clock starting at 0: times left over from a previous recording would make
            // the elapsed time underflow.
            _lastUpdateTime = 0;
            _nextUpdateTime = 0;
            _nextKeyframeTime = 0;
            _lastPushedFrame = -1;
            _shouldRunUpdate = true;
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
            _shouldRunUpdate = false;
            _shouldSerialize = false;
            _serializationThread?.Join();
            _serializationThread = null;

            // Frames left behind by a failed serialization must not leak into the next recording.
            while (_frameQueue.TryTake(out _))
            {
            }

            foreach (var module in _frameDataRecorderModules)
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

        private enum Phase
        {
            EarlyUpdate,
            PreUpdate,
            Update,
            PreLateUpdate,
            PostLateUpdate,
            BeforeEnqueueFrameData,
            EnqueueFrameData,
            AfterEnqueueFrameData
        }

        /// <summary>
        /// Calls the given phase on every enabled frame data recorder module. This is the exception boundary
        /// between the frame loop and the modules: a module that throws is disabled, the others still run.
        /// </summary>
        private void RunPhase(Phase phase, ulong deltaTime, FrameInfo frame, RecorderContext ctx)
        {
            // ReSharper disable once ForCanBeConvertedToForeach
            for (var i = 0; i < _frameDataRecorderModules.Length; i++)
            {
                var module = _frameDataRecorderModules[i];

                if (ctx.Faults.IsDisabled(module))
                    continue;

                try
                {
                    switch (phase)
                    {
                        case Phase.EarlyUpdate:
                            module.EarlyUpdate(deltaTime, ctx);
                            break;
                        case Phase.PreUpdate:
                            module.PreUpdate(deltaTime, ctx);
                            break;
                        case Phase.Update:
                            module.Update(deltaTime, ctx);
                            break;
                        case Phase.PreLateUpdate:
                            module.PreLateUpdate(deltaTime, ctx);
                            break;
                        case Phase.PostLateUpdate:
                            module.PostLateUpdate(deltaTime, ctx);
                            break;
                        case Phase.BeforeEnqueueFrameData:
                            module.BeforeEnqueueFrameData(frame, ctx);
                            break;
                        case Phase.EnqueueFrameData:
                            module.EnqueueFrameData(frame, ctx);
                            break;
                        case Phase.AfterEnqueueFrameData:
                            module.AfterEnqueueFrameData(frame, ctx);
                            break;
                    }
                }
                catch (Exception e)
                {
                    ctx.Faults.Disable(module, phase.ToString(), e);
                }
            }
        }

        private void EarlyUpdate(RecorderContext ctx)
        {
            UpdateShouldRunUpdateFlag(ctx);

            if (!_shouldRunUpdate || !ctx.IsRecording)
                return;

            RunPhase(Phase.EarlyUpdate, _deltaTime, default, ctx);
        }

        // Records a frame per update interval, keeping the remainder so that the recorded rate converges to the update
        // rate: a frame within half a frame of its due time is recorded now rather than a frame late.
        private void UpdateShouldRunUpdateFlag(RecorderContext ctx)
        {
            if (!ctx.IsRecording)
            {
                _shouldRunUpdate = false;
                return;
            }

            var time = ctx.CurrentRecord.Time;
            var halfFrame = (ulong)(Time.unscaledDeltaTime * 500_000_000);
            _shouldRunUpdate = time + halfFrame >= _nextUpdateTime;

            if (!_shouldRunUpdate)
                return;

            _deltaTime = time - _lastUpdateTime;
            _lastUpdateTime = time;
            // After a hitch, the next frame is due at once rather than several frames catching up.
            _nextUpdateTime = Math.Max(_nextUpdateTime + _updateInterval, time);
        }

        private void PreUpdate(RecorderContext ctx)
        {
            if (!_shouldRunUpdate || !ctx.IsRecording)
                return;

            RunPhase(Phase.PreUpdate, _deltaTime, default, ctx);
        }

        private void Update(RecorderContext ctx)
        {
            if (!_shouldRunUpdate || !ctx.IsRecording)
                return;

            RunPhase(Phase.Update, _deltaTime, default, ctx);
        }

        private void PreLateUpdate(RecorderContext ctx)
        {
            if (!_shouldRunUpdate || !ctx.IsRecording)
                return;

            RunPhase(Phase.PreLateUpdate, _deltaTime, default, ctx);
        }

        private void PostLateUpdate(RecorderContext ctx)
        {
            if (!_shouldRunUpdate || !ctx.IsRecording)
                return;

            RunPhase(Phase.PostLateUpdate, _deltaTime, default, ctx);

            var timestamp = ctx.CurrentRecord.Time;
            var frame = Time.frameCount;
            PushFrame(timestamp, frame, ctx);
        }

        /// <summary>Records the changes made since the last recorded frame, when the recording stops.</summary>
        internal void PushFinalFrame(RecorderContext ctx)
        {
            // Frames are keyed by Unity frame: a frame recorded in this one already holds its changes.
            if (Time.frameCount != _lastPushedFrame)
                PushFrame(ctx.CurrentRecord.Time, Time.frameCount, ctx);
        }

        private void PushFrame(ulong timestamp, int frameNumber, RecorderContext ctx)
        {
            var isFirstFrame = _lastPushedFrame < 0;
            _lastPushedFrame = frameNumber;

            // A keyframe waits past the interval until keyframes take at most their share of the record.
            var isKeyframe = _keyframeInterval > 0 && timestamp >= _nextKeyframeTime &&
                             ctx.CurrentRecord.CanStartKeyframe(_maxKeyframeShare);
            if (isKeyframe)
                _nextKeyframeTime = timestamp + _keyframeInterval;

            // The first frame is a keyframe: every object is created in it. A later keyframe is a snapshot just after
            // the frame of its changes, which a reader playing the record through skips: a nanosecond after, so that
            // its segment starts with it.
            if (isFirstFrame || !isKeyframe)
            {
                Push(new FrameInfo(timestamp, frameNumber, isKeyframe), isKeyframe, ctx);
                return;
            }

            Push(new FrameInfo(timestamp, frameNumber), true, ctx);
            Push(new FrameInfo(timestamp + 1, frameNumber, true, true), false, ctx);
        }

        // Objects found destroyed before collection are recorded destroyed in this very frame: all of them are checked
        // before a keyframe, which recreates every recorded object.
        private void Push(FrameInfo frame, bool checkDestroyedObjects, RecorderContext ctx)
        {
            // Announced at once: samples recorded from now on, possibly before the frame is serialized, belong to the
            // keyframe's segment.
            if (frame.IsKeyframe)
                ctx.CurrentRecord.AddKeyframe(frame);

            RunPhase(Phase.BeforeEnqueueFrameData, 0, frame, ctx);
            if (checkDestroyedObjects)
                ctx.RequestDestroyedObjectsSweep();
            ctx.StopRecordingDestroyedObjectsIfRequested();
            RunPhase(Phase.EnqueueFrameData, 0, frame, ctx);
            _frameQueue.Add(frame);
            RunPhase(Phase.AfterEnqueueFrameData, 0, frame, ctx);
        }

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
            foreach (var module in _frameDataRecorderModules)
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