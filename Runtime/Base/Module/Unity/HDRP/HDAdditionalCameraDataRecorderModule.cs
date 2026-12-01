#if HDRP_ENABLED
using Google.Protobuf.WellKnownTypes;
using PLUME.Base.Module.Unity.Common;
using PLUME.Sample.Unity;
using PLUME.Sample.Unity.HDRP;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.Scripting;
using static PLUME.Core.Utils.SampleUtils;

namespace PLUME.Base.Module.Unity.HDRP
{
    [Preserve]
    public class HDAdditionalCameraDataRecorderModule : PolledComponentRecorderModule<HDAdditionalCameraData,
        HDAdditionalCameraDataRecorderModule.State, HDAdditionalCameraDataCreate, HDAdditionalCameraDataDestroy,
        HDAdditionalCameraDataUpdate, Empty>
    {
        public struct State
        {
            public bool Enabled;
            public HDAdditionalCameraData.ClearColorMode ClearColorMode;
            public Color BackgroundColorHdr;
            public bool ClearDepth;
            public int VolumeLayerMask;
            public UnityEngine.Transform VolumeAnchorOverride;
            public HDAdditionalCameraData.AntialiasingMode Antialiasing;
            public HDAdditionalCameraData.SMAAQualityLevel SmaaQuality;
            public HDAdditionalCameraData.TAAQualityLevel TaaQuality;
            public bool Dithering;
            public bool StopNans;
            public bool CustomRenderingSettings;
            public bool XrRendering;

            // Physical camera properties: HDRP reads them from the sibling camera.
            public float FocusDistance;
            public int Iso;
            public float ShutterSpeed;
            public float Aperture;
        }

        protected override bool PollOnlyChanged => true;

        // Set on the camera, which notifies the camera rather than this component.
        protected override bool ChangedWithoutNotification(HDAdditionalCameraData cameraData, in State recorded)
        {
            var camera = cameraData != null ? cameraData.GetComponent<UnityEngine.Camera>() : null;
            return camera != null && (StateDiff.Changed(recorded.FocusDistance, camera.focusDistance) ||
                                      recorded.Iso != camera.iso ||
                                      StateDiff.Changed(recorded.ShutterSpeed, camera.shutterSpeed) ||
                                      StateDiff.Changed(recorded.Aperture, camera.aperture));
        }

        protected override HDAdditionalCameraDataCreate CreateCreateSample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override HDAdditionalCameraDataDestroy CreateDestroySample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override HDAdditionalCameraDataUpdate CreateUpdateSample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override State ReadState(HDAdditionalCameraData cameraData)
        {
            var camera = cameraData.GetComponent<UnityEngine.Camera>();
            return new State
            {
                Enabled = cameraData.enabled,
                ClearColorMode = cameraData.clearColorMode,
                BackgroundColorHdr = cameraData.backgroundColorHDR,
                ClearDepth = cameraData.clearDepth,
                VolumeLayerMask = cameraData.volumeLayerMask.value,
                VolumeAnchorOverride = cameraData.volumeAnchorOverride,
                Antialiasing = cameraData.antialiasing,
                SmaaQuality = cameraData.SMAAQuality,
                TaaQuality = cameraData.TAAQuality,
                Dithering = cameraData.dithering,
                StopNans = cameraData.stopNaNs,
                CustomRenderingSettings = cameraData.customRenderingSettings,
                XrRendering = cameraData.xrRendering,
                FocusDistance = camera.focusDistance,
                Iso = camera.iso,
                ShutterSpeed = camera.shutterSpeed,
                Aperture = camera.aperture
            };
        }

        protected override void WriteChanges(bool full, ref State r, in State c, UpdateSampleBuilder sample)
        {
            if (StateDiff.Take(full, ref r.Enabled, c.Enabled))
                sample.Get().Enabled = c.Enabled;
            if (StateDiff.Take(full, ref r.ClearColorMode, c.ClearColorMode))
                sample.Get().ClearColorMode = c.ClearColorMode.ToPayload();
            if (StateDiff.Take(full, ref r.BackgroundColorHdr, c.BackgroundColorHdr))
                sample.Get().BackgroundColorHdr = c.BackgroundColorHdr.ToPayload();
            if (StateDiff.Take(full, ref r.ClearDepth, c.ClearDepth))
                sample.Get().ClearDepth = c.ClearDepth;
            if (StateDiff.Take(full, ref r.VolumeLayerMask, c.VolumeLayerMask))
                sample.Get().VolumeLayerMask = c.VolumeLayerMask;
            if (StateDiff.Take(full, ref r.VolumeAnchorOverride, c.VolumeAnchorOverride))
                sample.Get().VolumeAnchorOverride = GetComponentIdentifierPayload(c.VolumeAnchorOverride);
            if (StateDiff.Take(full, ref r.Antialiasing, c.Antialiasing))
                sample.Get().Antialiasing = c.Antialiasing.ToPayload();
            if (StateDiff.Take(full, ref r.SmaaQuality, c.SmaaQuality))
                sample.Get().SmaaQuality = c.SmaaQuality.ToPayload();
            if (StateDiff.Take(full, ref r.TaaQuality, c.TaaQuality))
                sample.Get().TaaQuality = c.TaaQuality.ToPayload();
            if (StateDiff.Take(full, ref r.Dithering, c.Dithering))
                sample.Get().Dithering = c.Dithering;
            if (StateDiff.Take(full, ref r.StopNans, c.StopNans))
                sample.Get().StopNans = c.StopNans;
            if (StateDiff.Take(full, ref r.CustomRenderingSettings, c.CustomRenderingSettings))
                sample.Get().CustomRenderingSettings = c.CustomRenderingSettings;
            if (StateDiff.Take(full, ref r.XrRendering, c.XrRendering))
                sample.Get().XrRendering = c.XrRendering;
            if (StateDiff.Take(full, ref r.FocusDistance, c.FocusDistance))
                sample.Get().FocusDistance = c.FocusDistance;
            if (StateDiff.Take(full, ref r.Iso, c.Iso))
                sample.Get().Iso = c.Iso;
            if (StateDiff.Take(full, ref r.ShutterSpeed, c.ShutterSpeed))
                sample.Get().ShutterSpeed = c.ShutterSpeed;
            if (StateDiff.Take(full, ref r.Aperture, c.Aperture))
                sample.Get().Aperture = c.Aperture;
        }
    }
}
#endif
