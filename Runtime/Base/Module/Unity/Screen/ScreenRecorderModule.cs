using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Core.Utils;
using PLUME.Sample.Unity;
using UnityEngine.Scripting;

namespace PLUME.Base.Module.Unity
{
    /// <summary>
    /// Records the display the application renders to, at the start, at keyframes and when it changes: Unity notifies
    /// none of its changes (e.g. the window moved to another display), checked every second.
    /// </summary>
    [Preserve]
    public class ScreenRecorderModule : FrameDataRecorderModule<NoFrameData>
    {
        private const ulong CheckInterval = 1_000_000_000; // in nanoseconds

        private ScreenUpdate _recorded;
        private ulong _nextCheckTime;

        protected override void OnStartRecording(RecorderContext ctx)
        {
            base.OnStartRecording(ctx);
            _recorded = null;
            _nextCheckTime = 0;
            Record(ctx);
        }

        protected override void OnKeyframe(RecorderContext ctx)
        {
            base.OnKeyframe(ctx);
            _recorded = null;
            Record(ctx);
        }

        protected override void OnUpdate(ulong deltaTime, RecorderContext ctx)
        {
            base.OnUpdate(deltaTime, ctx);
            var time = ctx.CurrentRecord.Time;
            if (time < _nextCheckTime)
                return;

            _nextCheckTime = time + CheckInterval;
            Record(ctx);
        }

        protected override NoFrameData CollectFrameData(FrameInfo frameInfo, RecorderContext ctx) => null;

        private void Record(RecorderContext ctx)
        {
            var sample = GetScreen();
            if (sample.Equals(_recorded))
                return;

            _recorded = sample;
            ctx.CurrentRecord.RecordTimestampedManagedSample(sample);
        }

        internal static ScreenUpdate GetScreen()
        {
            var resolution = UnityEngine.Screen.currentResolution;
            return new ScreenUpdate
            {
                Width = (uint)resolution.width,
                Height = (uint)resolution.height,
                RefreshRate = resolution.refreshRateRatio.value,
                FullScreenMode = UnityEngine.Screen.fullScreenMode.ToPayload(),
                WindowWidth = (uint)UnityEngine.Screen.width,
                WindowHeight = (uint)UnityEngine.Screen.height
            };
        }
    }
}
