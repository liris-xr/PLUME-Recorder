using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Sample.Unity;
using UnityEngine.Scripting;
using BatteryStatus = PLUME.Sample.Unity.BatteryStatus;

namespace PLUME.Base.Module.Unity.Session
{
    /// <summary>
    /// Records the battery of the device running the application (e.g. a standalone headset), at the start, at
    /// keyframes and when it changes, checked every second: Unity notifies none of its changes. Nothing without a
    /// battery.
    /// </summary>
    [Preserve]
    public class BatteryRecorderModule : FrameDataRecorderModule<NoFrameData>
    {
        private const ulong CheckInterval = 1_000_000_000; // in nanoseconds

        // Null when it must be recorded whatever it is: at the start and at keyframes.
        private (uint Level, BatteryStatus Status)? _recorded;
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
            // -1 without a battery.
            var level = UnityEngine.SystemInfo.batteryLevel;
            if (level < 0)
                return;

            var battery = (Level: (uint)(level * 100 + 0.5f), Status: ToPayload(UnityEngine.SystemInfo.batteryStatus));
            if (_recorded == battery)
                return;

            _recorded = battery;
            ctx.CurrentRecord.RecordTimestampedManagedSample(new BatteryUpdate
                { Level = battery.Level, Status = battery.Status });
        }

        internal static BatteryStatus ToPayload(UnityEngine.BatteryStatus status) => status switch
        {
            UnityEngine.BatteryStatus.Charging => BatteryStatus.Charging,
            UnityEngine.BatteryStatus.Discharging => BatteryStatus.Discharging,
            UnityEngine.BatteryStatus.NotCharging => BatteryStatus.NotCharging,
            UnityEngine.BatteryStatus.Full => BatteryStatus.Full,
            _ => BatteryStatus.Unknown
        };
    }
}
