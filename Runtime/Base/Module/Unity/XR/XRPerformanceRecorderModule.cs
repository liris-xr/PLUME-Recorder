#if OPENXR_1_11_ENABLED
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Sample.Unity;
using UnityEngine.Scripting;
using UnityEngine.XR.OpenXR.Features.Extensions.PerformanceSettings;

namespace PLUME.Base.Module.Unity.XR
{
    /// <summary>
    /// Records the changes of the XR device's performance that the OpenXR runtime notifies, e.g. it throttles as it
    /// heats: only when the application enables the OpenXR plugin's "XR Performance Settings" feature and the runtime
    /// supports XR_EXT_performance_settings.
    /// </summary>
    [Preserve]
    public class XRPerformanceRecorderModule : FrameDataRecorderModule<NoFrameData>
    {
        protected override void OnCreate(RecorderContext ctx)
        {
            base.OnCreate(ctx);
            Subscribe<PerformanceChangeNotification>(
                h => XrPerformanceSettingsFeature.OnXrPerformanceChangeNotification += h.Invoke,
                h => XrPerformanceSettingsFeature.OnXrPerformanceChangeNotification -= h.Invoke,
                notification => ctx.CurrentRecord.RecordTimestampedManagedSample(ToSample(notification)));
        }

        protected override NoFrameData CollectFrameData(FrameInfo frameInfo, RecorderContext ctx) => null;

        internal static XRPerformanceNotification ToSample(PerformanceChangeNotification notification) => new()
        {
            // Same values.
            Domain = (XRPerformanceDomain)notification.domain,
            SubDomain = (XRPerformanceSubDomain)notification.subDomain,
            Level = notification.toLevel switch
            {
                PerformanceNotificationLevel.Normal => XRPerformanceLevel.Normal,
                PerformanceNotificationLevel.Warning => XRPerformanceLevel.Warning,
                _ => XRPerformanceLevel.Impaired
            }
        };
    }
}
#endif
