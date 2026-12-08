#if LEGACY_INPUT_HELPERS_ENABLED
using Google.Protobuf.WellKnownTypes;
using PLUME.Base.Module.Unity.Common;
using PLUME.Core.Recorder;
using PLUME.Core.Utils;
using PLUME.Sample.Unity;
using PLUME.Sample.Unity.XR;
using UnityEngine.Scripting;
using TrackedPoseDriver = UnityEngine.SpatialTracking.TrackedPoseDriver;

namespace PLUME.Base.Module.Unity.XR
{
    /// <summary>
    /// Records the tracked pose drivers of the XR Legacy Input Helpers, whose pose can be relative to an origin pose:
    /// polled every frame, as they are few and cheap to read.
    /// </summary>
    [Preserve]
    public class LegacyTrackedPoseDriverRecorderModule : PolledComponentRecorderModule<TrackedPoseDriver,
        LegacyTrackedPoseDriverRecorderModule.State, LegacyTrackedPoseDriverCreate, LegacyTrackedPoseDriverDestroy,
        LegacyTrackedPoseDriverUpdate, Empty>
    {
        public struct State
        {
            public bool Enabled;
            public bool UseRelativeTransform;
            public UnityEngine.Vector3 OriginPosition;
            public UnityEngine.Quaternion OriginRotation;
        }

        protected override LegacyTrackedPoseDriverCreate CreateCreateSample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override LegacyTrackedPoseDriverDestroy CreateDestroySample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override LegacyTrackedPoseDriverUpdate CreateUpdateSample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override State ReadState(TrackedPoseDriver driver) => new()
        {
            Enabled = driver.enabled,
            UseRelativeTransform = driver.UseRelativeTransform,
            OriginPosition = driver.originPose.position,
            OriginRotation = driver.originPose.rotation
        };

        protected override void WriteChanges(bool full, ref State r, in State c, UpdateSampleBuilder sample,
            RecorderContext ctx)
        {
            if (StateDiff.Take(full, ref r.Enabled, c.Enabled))
                sample.Get().Enabled = c.Enabled;
            if (StateDiff.Take(full, ref r.UseRelativeTransform, c.UseRelativeTransform))
                sample.Get().UseRelativeTransform = c.UseRelativeTransform;
            if (StateDiff.Take(full, ref r.OriginPosition, c.OriginPosition))
                sample.Get().OriginPosition = c.OriginPosition.ToPayload();
            if (StateDiff.Take(full, ref r.OriginRotation, c.OriginRotation))
                sample.Get().OriginRotation = c.OriginRotation.ToPayload();
        }
    }
}
#endif
