#if XR_CORE_UTILS_ENABLED
using Google.Protobuf.WellKnownTypes;
using PLUME.Base.Module.Unity.Common;
using PLUME.Core.Recorder;
using PLUME.Sample.Unity;
using PLUME.Sample.Unity.XR;
using Unity.XR.CoreUtils;
using UnityEngine.Scripting;
using static PLUME.Core.Utils.SampleUtils;

namespace PLUME.Base.Module.Unity.XR
{
    /// <summary>
    /// Records the origins of the XR rigs, the anchors of the tracking space in the scene: polled every frame, as they
    /// are few and cheap to read.
    /// </summary>
    [Preserve]
    public class XROriginRecorderModule : PolledComponentRecorderModule<XROrigin, XROriginRecorderModule.State,
        XROriginCreate, XROriginDestroy, XROriginUpdate, Empty>
    {
        public struct State
        {
            public bool Enabled;
            public UnityEngine.Camera Camera;
            public UnityEngine.GameObject CameraFloorOffsetObject;
            public XROrigin.TrackingOriginMode RequestedTrackingOriginMode;
            public float CameraYOffset;
        }

        protected override XROriginCreate CreateCreateSample(ComponentIdentifier id) => new() { Component = id };

        protected override XROriginDestroy CreateDestroySample(ComponentIdentifier id) => new() { Component = id };

        protected override XROriginUpdate CreateUpdateSample(ComponentIdentifier id) => new() { Component = id };

        protected override State ReadState(XROrigin origin) => new()
        {
            Enabled = origin.enabled,
            Camera = origin.Camera,
            CameraFloorOffsetObject = origin.CameraFloorOffsetObject,
            RequestedTrackingOriginMode = origin.RequestedTrackingOriginMode,
            CameraYOffset = origin.CameraYOffset
        };

        protected override void WriteChanges(bool full, ref State r, in State c, UpdateSampleBuilder sample,
            RecorderContext ctx)
        {
            if (StateDiff.Take(full, ref r.Enabled, c.Enabled))
                sample.Get().Enabled = c.Enabled;
            if (StateDiff.Take(full, ref r.Camera, c.Camera))
                sample.Get().Camera = ctx.GetComponentIdentifierPayload(c.Camera);
            if (StateDiff.Take(full, ref r.CameraFloorOffsetObject, c.CameraFloorOffsetObject))
                sample.Get().CameraFloorOffsetObject = ctx.GetGameObjectIdentifierPayload(c.CameraFloorOffsetObject);
            if (StateDiff.Take(full, ref r.RequestedTrackingOriginMode, c.RequestedTrackingOriginMode))
                sample.Get().RequestedTrackingOriginMode = ToPayload(c.RequestedTrackingOriginMode);
            if (StateDiff.Take(full, ref r.CameraYOffset, c.CameraYOffset))
                sample.Get().CameraYOffset = c.CameraYOffset;
        }

        private static RequestedTrackingOriginMode ToPayload(XROrigin.TrackingOriginMode mode) => mode switch
        {
            XROrigin.TrackingOriginMode.NotSpecified => RequestedTrackingOriginMode.NotSpecified,
            XROrigin.TrackingOriginMode.Device => RequestedTrackingOriginMode.Device,
            XROrigin.TrackingOriginMode.Floor => RequestedTrackingOriginMode.Floor,
            _ => UnknownEnumValue<XROrigin.TrackingOriginMode, RequestedTrackingOriginMode>(mode)
        };
    }
}
#endif
