using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Linq;

namespace PLUME.Core.Recorder.Module.Frame
{
    /// <summary>
    /// Records Unity frames: runs the phases of the frame data modules at the update rate, and queues each recorded
    /// frame for serialization, with a keyframe at the keyframe interval. Called at each step of the player loop by
    /// <see cref="FrameRecorderModule"/>, by tests without it.
    /// </summary>
    internal sealed class FrameStepper
    {
        /// <summary>In the order they collect, then serialize, their frame data.</summary>
        internal readonly IFrameDataRecorderModule[] Modules;

        private readonly RecorderContext _ctx;
        private readonly BlockingCollection<FrameInfo> _frameQueue;
        private readonly Func<ulong> _clock;

        private readonly ulong _updateInterval; // in nanoseconds, 0 to record every frame
        private readonly ulong _keyframeInterval; // in nanoseconds, 0 for no keyframe
        private readonly float _maxKeyframeShare;
        private ulong _nextKeyframeTime; // in nanoseconds
        private ulong _nextUpdateTime; // in nanoseconds
        private int _lastPushedFrame;

        private ulong _lastUpdateTime; // in nanoseconds
        private ulong _deltaTime; // in nanoseconds
        private bool _shouldRunUpdate;

        /// <summary>
        /// The main thread time that the recorded frames took so far, in <see cref="Stopwatch"/> ticks: the recorder's
        /// own cost.
        /// </summary>
        internal long MainThreadTicks { get; private set; }

        /// <param name="frameQueue">Where the recorded frames are queued for serialization.</param>
        /// <param name="clock">The time of the current record, in nanoseconds, which timestamps the frames.</param>
        internal FrameStepper(RecorderContext ctx, BlockingCollection<FrameInfo> frameQueue, Func<ulong> clock,
            ulong updateInterval, ulong keyframeInterval, float maxKeyframeShare)
        {
            _ctx = ctx;
            _frameQueue = frameQueue;
            _clock = clock;
            _updateInterval = updateInterval;
            _keyframeInterval = keyframeInterval;
            _maxKeyframeShare = maxKeyframeShare;
            Modules = ctx.Modules.OfType<IFrameDataRecorderModule>()
                .OrderBy(module => module is IUnbundledAssetRecorderModule).ToArray();
        }

        internal void StartRecording()
        {
            // Each record has its own clock starting at 0: times left over from a previous recording would make
            // the elapsed time underflow.
            _lastUpdateTime = 0;
            _nextUpdateTime = 0;
            _nextKeyframeTime = 0;
            _lastPushedFrame = -1;
            _shouldRunUpdate = true;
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
        private void RunPhase(Phase phase, ulong deltaTime, FrameInfo frame)
        {
            // ReSharper disable once ForCanBeConvertedToForeach
            for (var i = 0; i < Modules.Length; i++)
            {
                var module = Modules[i];

                if (_ctx.Faults.IsDisabled(module))
                    continue;

                try
                {
                    switch (phase)
                    {
                        case Phase.EarlyUpdate:
                            module.EarlyUpdate(deltaTime, _ctx);
                            break;
                        case Phase.PreUpdate:
                            module.PreUpdate(deltaTime, _ctx);
                            break;
                        case Phase.Update:
                            module.Update(deltaTime, _ctx);
                            break;
                        case Phase.PreLateUpdate:
                            module.PreLateUpdate(deltaTime, _ctx);
                            break;
                        case Phase.PostLateUpdate:
                            module.PostLateUpdate(deltaTime, _ctx);
                            break;
                        case Phase.BeforeEnqueueFrameData:
                            module.BeforeEnqueueFrameData(frame, _ctx);
                            break;
                        case Phase.EnqueueFrameData:
                            module.EnqueueFrameData(frame, _ctx);
                            break;
                        case Phase.AfterEnqueueFrameData:
                            module.AfterEnqueueFrameData(frame, _ctx);
                            break;
                    }
                }
                catch (Exception e)
                {
                    _ctx.Faults.Disable(module, phase.ToString(), e);
                }
            }
        }

        /// <summary>
        /// Starts a Unity frame, recorded when due at the update rate: then the other steps run the modules' phases.
        /// </summary>
        /// <param name="frameDuration">The duration of the previous Unity frame, in nanoseconds.</param>
        internal void EarlyUpdate(ulong frameDuration)
        {
            UpdateShouldRunUpdateFlag(frameDuration);

            if (!_shouldRunUpdate || !_ctx.IsRecording)
                return;

            var start = Stopwatch.GetTimestamp();
            RunPhase(Phase.EarlyUpdate, _deltaTime, default);
            MainThreadTicks += Stopwatch.GetTimestamp() - start;
        }

        // Records a frame per update interval, keeping the remainder so that the recorded rate converges to the update
        // rate: a frame within half a frame of its due time is recorded now rather than a frame late.
        private void UpdateShouldRunUpdateFlag(ulong frameDuration)
        {
            if (!_ctx.IsRecording)
            {
                _shouldRunUpdate = false;
                return;
            }

            var time = _clock();
            _shouldRunUpdate = time + frameDuration / 2 >= _nextUpdateTime;

            if (!_shouldRunUpdate)
                return;

            _deltaTime = time - _lastUpdateTime;
            _lastUpdateTime = time;
            // After a hitch, the next frame is due at once rather than several frames catching up.
            _nextUpdateTime = Math.Max(_nextUpdateTime + _updateInterval, time);
        }

        internal void PreUpdate()
        {
            if (!_shouldRunUpdate || !_ctx.IsRecording)
                return;

            var start = Stopwatch.GetTimestamp();
            RunPhase(Phase.PreUpdate, _deltaTime, default);
            MainThreadTicks += Stopwatch.GetTimestamp() - start;
        }

        internal void Update()
        {
            if (!_shouldRunUpdate || !_ctx.IsRecording)
                return;

            var start = Stopwatch.GetTimestamp();
            RunPhase(Phase.Update, _deltaTime, default);
            MainThreadTicks += Stopwatch.GetTimestamp() - start;
        }

        internal void PreLateUpdate()
        {
            if (!_shouldRunUpdate || !_ctx.IsRecording)
                return;

            var start = Stopwatch.GetTimestamp();
            RunPhase(Phase.PreLateUpdate, _deltaTime, default);
            MainThreadTicks += Stopwatch.GetTimestamp() - start;
        }

        /// <summary>Ends a Unity frame: when recorded, its frame is queued.</summary>
        internal void PostLateUpdate(int frameNumber)
        {
            if (!_shouldRunUpdate || !_ctx.IsRecording)
                return;

            var start = Stopwatch.GetTimestamp();
            RunPhase(Phase.PostLateUpdate, _deltaTime, default);
            PushFrame(_clock(), frameNumber);
            MainThreadTicks += Stopwatch.GetTimestamp() - start;
        }

        /// <summary>Records the changes made since the last recorded frame, when the recording stops.</summary>
        internal void PushFinalFrame(int frameNumber)
        {
            // Frames are keyed by Unity frame: a frame recorded in this one already holds its changes.
            if (frameNumber != _lastPushedFrame)
                PushFrame(_clock(), frameNumber);
        }

        private void PushFrame(ulong timestamp, int frameNumber)
        {
            var isFirstFrame = _lastPushedFrame < 0;
            _lastPushedFrame = frameNumber;

            // A keyframe waits past the interval until keyframes take at most their share of the record.
            var isKeyframe = _keyframeInterval > 0 && timestamp >= _nextKeyframeTime &&
                             _ctx.CurrentRecord.CanStartKeyframe(_maxKeyframeShare);
            if (isKeyframe)
                _nextKeyframeTime = timestamp + _keyframeInterval;

            // The first frame is a keyframe: every object is created in it. A later keyframe is a snapshot just after
            // the frame of its changes, which a reader playing the record through skips: a nanosecond after, so that
            // its segment starts with it.
            if (isFirstFrame || !isKeyframe)
            {
                Push(new FrameInfo(timestamp, frameNumber, isKeyframe), isKeyframe);
                return;
            }

            Push(new FrameInfo(timestamp, frameNumber), true);
            Push(new FrameInfo(timestamp + 1, frameNumber, true, true), false);
        }

        // Objects found destroyed before collection are recorded destroyed in this very frame: all of them are checked
        // before a keyframe, which recreates every recorded object.
        private void Push(FrameInfo frame, bool checkDestroyedObjects)
        {
            // Announced at once: samples recorded from now on, possibly before the frame is serialized, belong to the
            // keyframe's segment.
            if (frame.IsKeyframe)
                _ctx.CurrentRecord.AddKeyframe(frame);

            RunPhase(Phase.BeforeEnqueueFrameData, 0, frame);
            if (checkDestroyedObjects)
                _ctx.RequestDestroyedObjectsSweep();
            _ctx.StopRecordingDestroyedObjectsIfRequested();
            RunPhase(Phase.EnqueueFrameData, 0, frame);
            _frameQueue.Add(frame);
            RunPhase(Phase.AfterEnqueueFrameData, 0, frame);
        }
    }
}
