using System.Collections.Generic;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Core.Utils;
using UnityEngine.Scripting;

namespace PLUME.Base.Module.Unity.Timing
{
    /// <summary>
    /// Records the time step of every application frame, including the frames skipped by the recording rate, so that
    /// simulations (particles, visual effects) replay with the exact same steps, and the time settings when they
    /// change: time scale, fixed time step and target frame rate.
    /// </summary>
    [Preserve]
    public class TimeRecorderModule : FrameDataRecorderModule<TimeFrameData>
    {
        private struct TimeEarlyUpdate
        {
        }

        private readonly List<float> _deltaTimes = new();
        private readonly List<float> _unscaledDeltaTimes = new();
        private float _lastTimeScale = float.NaN;
        private float _lastFixedDeltaTime = float.NaN;
        private int? _lastTargetFrameRate;

        protected override void OnCreate(RecorderContext ctx)
        {
            base.OnCreate(ctx);
            PlayerLoopUtils.InjectEarlyUpdate<TimeEarlyUpdate>(() => AddTimeStep(ctx));
        }

        private void AddTimeStep(RecorderContext ctx)
        {
            if (!ctx.IsRecordingWith(this))
                return;

            _deltaTimes.Add(UnityEngine.Time.deltaTime);
            _unscaledDeltaTimes.Add(UnityEngine.Time.unscaledDeltaTime);
        }

        protected override void OnStopRecording(RecorderContext ctx)
        {
            base.OnStopRecording(ctx);
            _deltaTimes.Clear();
            _unscaledDeltaTimes.Clear();
            ResetLastSettings();
        }

        protected override void OnKeyframe(RecorderContext ctx)
        {
            base.OnKeyframe(ctx);
            ResetLastSettings();
        }

        private void ResetLastSettings()
        {
            _lastTimeScale = float.NaN;
            _lastFixedDeltaTime = float.NaN;
            _lastTargetFrameRate = null;
        }

        protected override TimeFrameData CollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            var timeScale = UnityEngine.Time.timeScale;
            var fixedDeltaTime = UnityEngine.Time.fixedDeltaTime;
            var targetFrameRate = UnityEngine.Application.targetFrameRate;
            var frameData = TimeFrameData.Pool.Get();
            frameData.Set(_deltaTimes, _unscaledDeltaTimes, timeScale.Equals(_lastTimeScale) ? null : timeScale,
                fixedDeltaTime.Equals(_lastFixedDeltaTime) ? null : fixedDeltaTime,
                targetFrameRate == _lastTargetFrameRate ? null : targetFrameRate);
            _lastTimeScale = timeScale;
            _lastFixedDeltaTime = fixedDeltaTime;
            _lastTargetFrameRate = targetFrameRate;
            _deltaTimes.Clear();
            _unscaledDeltaTimes.Clear();
            return frameData;
        }
    }
}
