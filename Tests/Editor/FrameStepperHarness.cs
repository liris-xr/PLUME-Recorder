using System;
using System.Collections.Concurrent;
using Google.Protobuf.Collections;
using Google.Protobuf.WellKnownTypes;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module.Frame;
using Unity.Collections;

namespace Tests.Editor
{
    /// <summary>
    /// Records frames as the recorder does, through its <see cref="FrameStepper"/>, without the player loop: each frame
    /// runs every phase of the context's frame data modules, then serializes the frame data they collected.
    /// </summary>
    internal sealed class FrameStepperHarness : IDisposable
    {
        // Far apart: the first frame is the only keyframe, unless one is asked for.
        private const ulong KeyframeInterval = 1_000_000_000;

        /// <summary>The record of the context, which the frames are recorded in.</summary>
        public readonly Record Record;

        private readonly RecorderContext _ctx;
        private readonly BlockingCollection<FrameInfo> _frameQueue = new();
        private readonly FrameStepper _stepper;
        private readonly FrameDataWriter _writer = new(Allocator.Persistent);
        private NativeList<byte> _frameData = new(Allocator.Persistent);
        private ulong _time;
        private int _frameNumber;

        public FrameStepperHarness(RecorderContext ctx)
        {
            _ctx = ctx;
            Record = new Record(new Clock(), new RecordMetadata("frames", "", DateTime.UtcNow), Allocator.Persistent);
            ctx.CurrentRecord = Record;
            _stepper = new FrameStepper(ctx, _frameQueue, () => _time, 0, KeyframeInterval, 0.1f);
            _stepper.StartRecording();
        }

        /// <summary>
        /// Records a frame. The first one is a keyframe, a later one when asked: the keyframe interval elapses first.
        /// </summary>
        /// <returns>The size of the frame data the modules serialized, a keyframe's snapshot included.</returns>
        public int RunFrame(bool keyframe = false)
        {
            _time += keyframe ? KeyframeInterval : 1;
            _stepper.EarlyUpdate(0);
            _stepper.PreUpdate();
            _stepper.Update();
            _stepper.PreLateUpdate();
            _stepper.PostLateUpdate(_frameNumber++);

            // As the record's writer once it starts the keyframe's segment: the next keyframe can start.
            Record.RemoveKeyframe();

            _frameData.Clear();
            while (_frameQueue.TryTake(out var frame))
            {
                _writer.Clear();
                foreach (var module in _stepper.Modules)
                {
                    if (!_ctx.Faults.IsDisabled(module))
                        module.SerializeFrameData(frame, _writer);
                }

                _writer.CopyTo(_frameData);
            }

            return _frameData.Length;
        }

        /// <summary>Records a frame as <see cref="RunFrame"/>, returning the samples the modules serialized.</summary>
        public RepeatedField<Any> RunFrameSamples(bool keyframe = false)
        {
            RunFrame(keyframe);
            return PLUME.Sample.Unity.Frame.Parser.ParseFrom(_frameData.AsArray().ToArray()).Data;
        }

        public void Dispose()
        {
            _frameData.Dispose();
            _writer.Dispose();
            _frameQueue.Dispose();
            Record.Dispose();
        }
    }
}
