#if HDRP_ENABLED
using System.Collections.Generic;
using Google.Protobuf.WellKnownTypes;
using PLUME.Base.Module.Unity.Common;
using PLUME.Core.Object.SafeRef;
using PLUME.Core.Recorder;
using PLUME.Sample.Unity;
using PLUME.Sample.Unity.HDRP;
using UnityEngine;
using UnityEngine.Rendering;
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

            // Whether each FrameSettingsField is enabled, null until the camera renders.
            public (ulong Low, ulong High)? FrameSettings;
        }

        // The frame settings each camera last rendered with: HDRP only computes them when rendering the camera.
        private readonly Dictionary<UnityEngine.Camera, (ulong Low, ulong High)> _renderedFrameSettings = new();

        // HDRP keeps the sibling camera private: looked up once rather than every frame.
        private readonly Dictionary<HDAdditionalCameraData, UnityEngine.Camera> _cameras = new();

        protected override bool PollOnlyChanged => true;

        protected override void OnCreate(RecorderContext ctx)
        {
            base.OnCreate(ctx);
            Subscribe<System.Action<ScriptableRenderContext, UnityEngine.Camera>>(
                h => RenderPipelineManager.endCameraRendering += h, h => RenderPipelineManager.endCameraRendering -= h,
                (_, camera) =>
                {
                    if (camera.cameraType == CameraType.Game && ctx.IsRecordingWith(this))
                        _renderedFrameSettings[camera] = ReadFrameSettings(HDCamera.GetOrCreate(camera).frameSettings);
                });
        }

        protected override void OnStopRecording(RecorderContext ctx)
        {
            base.OnStopRecording(ctx);
            _renderedFrameSettings.Clear();
            _cameras.Clear();
        }

        protected override void OnObjectMarkedDestroyed(IComponentSafeRef<HDAdditionalCameraData> objSafeRef,
            RecorderContext ctx)
        {
            base.OnObjectMarkedDestroyed(objSafeRef, ctx);
            _cameras.Remove(objSafeRef.Component);
        }

        private UnityEngine.Camera CameraOf(HDAdditionalCameraData cameraData)
        {
            if (!_cameras.TryGetValue(cameraData, out var camera))
                _cameras[cameraData] = camera = cameraData.GetComponent<UnityEngine.Camera>();
            return camera;
        }

        private static (ulong Low, ulong High) ReadFrameSettings(FrameSettings frameSettings)
        {
            ulong low = 0, high = 0;
            for (var bit = 0; bit < 64; bit++)
            {
                if (frameSettings.IsEnabled((FrameSettingsField)bit))
                    low |= 1UL << bit;
                if (frameSettings.IsEnabled((FrameSettingsField)(bit + 64)))
                    high |= 1UL << bit;
            }

            return (low, high);
        }

        private (ulong Low, ulong High)? RenderedFrameSettings(UnityEngine.Camera camera) =>
            camera != null && _renderedFrameSettings.TryGetValue(camera, out var frameSettings)
                ? frameSettings
                : null;

        // Set on the camera, which notifies the camera rather than this component.
        protected override bool ChangedWithoutNotification(HDAdditionalCameraData cameraData, in State recorded)
        {
            var camera = cameraData != null ? CameraOf(cameraData) : null;
            return camera != null && (StateDiff.Changed(recorded.FocusDistance, camera.focusDistance) ||
                                      recorded.Iso != camera.iso ||
                                      StateDiff.Changed(recorded.ShutterSpeed, camera.shutterSpeed) ||
                                      StateDiff.Changed(recorded.Aperture, camera.aperture) ||
                                      !Equals(recorded.FrameSettings, RenderedFrameSettings(camera)));
        }

        protected override HDAdditionalCameraDataCreate CreateCreateSample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override HDAdditionalCameraDataDestroy CreateDestroySample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override HDAdditionalCameraDataUpdate CreateUpdateSample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override State ReadState(HDAdditionalCameraData cameraData)
        {
            var camera = CameraOf(cameraData);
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
                Aperture = camera.aperture,
                FrameSettings = RenderedFrameSettings(camera)
            };
        }

        protected override void WriteChanges(bool full, ref State r, in State c, UpdateSampleBuilder sample,
            RecorderContext ctx)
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
                sample.Get().VolumeAnchorOverride = ctx.GetComponentIdentifierPayload(c.VolumeAnchorOverride);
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
            if (StateDiff.Take(full, ref r.FrameSettings, c.FrameSettings) && c.FrameSettings is { } frameSettings)
                sample.Get().FrameSettings = new HDFrameSettings
                    { EnabledLow = frameSettings.Low, EnabledHigh = frameSettings.High };
        }
    }
}
#endif
