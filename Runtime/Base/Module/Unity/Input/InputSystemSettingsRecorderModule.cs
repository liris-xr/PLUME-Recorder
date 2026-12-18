#if INPUT_SYSTEM_ENABLED
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Sample.Unity.Settings;
using UnityEngine.InputSystem;
using UnityEngine.Scripting;

namespace PLUME.Base.Module.Unity.Input
{
    /// <summary>
    /// Records the settings of the Input System that decide when it reads input, at the start, at keyframes and when
    /// they change, checked every second: the polling frequency's changes are not notified.
    /// </summary>
    [Preserve]
    public class InputSystemSettingsRecorderModule : FrameDataRecorderModule<NoFrameData>
    {
        private const ulong CheckInterval = 1_000_000_000; // in nanoseconds

        // Null when they must be recorded whatever they are: at the start and at keyframes.
        private (InputSettings.UpdateMode, InputSettings.BackgroundBehavior, float)? _recorded;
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
            var settings = InputSystem.settings;
            var current = (settings.updateMode, settings.backgroundBehavior, InputSystem.pollingFrequency);
            if (_recorded == current)
                return;

            _recorded = current;
            ctx.CurrentRecord.RecordTimestampedManagedSample(new InputSystemSettingsUpdate
            {
                UpdateMode = settings.updateMode switch
                {
                    InputSettings.UpdateMode.ProcessEventsInDynamicUpdate => InputUpdateMode.DynamicUpdate,
                    InputSettings.UpdateMode.ProcessEventsInFixedUpdate => InputUpdateMode.FixedUpdate,
                    InputSettings.UpdateMode.ProcessEventsManually => InputUpdateMode.Manual,
                    _ => InputUpdateMode.Unspecified
                },
                // Same values.
                BackgroundBehavior = (InputBackgroundBehavior)settings.backgroundBehavior,
                PollingFrequency = InputSystem.pollingFrequency
            });
        }
    }
}
#endif
