using Google.Protobuf.WellKnownTypes;
using PLUME.Base.Module.Unity.Common;
using PLUME.Core.Recorder;
using PLUME.Sample.Unity;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Scripting;
using static PLUME.Core.Utils.SampleUtils;

namespace PLUME.Base.Module.Unity.Camera
{
    /// <summary>
    /// Records a camera when it may have changed, and when its output size changes with the window or the XR display.
    /// Its matrices, derived from its transform and lens or jittered every frame by some render pipelines, are only
    /// recorded when it starts being recorded.
    /// </summary>
    [Preserve]
    public class CameraRecorderModule : PolledComponentRecorderModule<UnityEngine.Camera, CameraRecorderModule.State,
        CameraCreate, CameraDestroy, CameraUpdate, Empty>
    {
        public struct State
        {
            public bool Enabled;
            public UnityEngine.Camera Camera;
            public float NearClipPlane;
            public float FarClipPlane;
            public float FieldOfView;
            public UnityEngine.RenderingPath RenderingPath;
            public bool AllowHdr;
            public bool AllowMsaa;
            public bool AllowDynamicResolution;
            public bool ForceIntoRenderTexture;
            public bool Orthographic;
            public float OrthographicSize;
            public UnityEngine.Rendering.OpaqueSortMode OpaqueSortMode;
            public UnityEngine.TransparencySortMode TransparencySortMode;
            public Vector3 TransparencySortAxis;
            public float Depth;
            public float Aspect;
            public int CullingMask;
            public int EventMask;
            public bool LayerCullSpherical;
            public UnityEngine.CameraType CameraType;
            public bool UseOcclusionCulling;
            public Color BackgroundColor;
            public UnityEngine.CameraClearFlags ClearFlags;
            public UnityEngine.DepthTextureMode DepthTextureMode;
            public bool ClearStencilAfterLightingPass;
            public bool UsePhysicalProperties;
            public Vector2 SensorSize;
            public Vector2 LensShift;
            public float FocalLength;
            public UnityEngine.Camera.GateFitMode GateFit;
            public Rect Rect;
            public Rect PixelRect;
            public RenderTexture TargetTexture;
            public int TargetDisplay;
            public bool UseJitteredProjectionMatrixForTransparentRendering;
            public float StereoSeparation;
            public float StereoConvergence;
            public UnityEngine.StereoTargetEyeMask StereoTargetEye;
        }

        protected override bool PollOnlyChanged => true;

        protected override CameraCreate CreateCreateSample(ComponentIdentifier id) => new() { Component = id };

        protected override CameraDestroy CreateDestroySample(ComponentIdentifier id) => new() { Component = id };

        protected override CameraUpdate CreateUpdateSample(ComponentIdentifier id) => new() { Component = id };

        // XR and window resizes write these without notification.
        protected override bool ChangedWithoutNotification(UnityEngine.Camera camera, in State recorded) =>
            camera != null && (camera.pixelRect != recorded.PixelRect ||
                               StateDiff.Changed(recorded.FieldOfView, camera.fieldOfView) ||
                               StateDiff.Changed(recorded.Aspect, camera.aspect) ||
                               StateDiff.Changed(recorded.StereoSeparation, camera.stereoSeparation));

        protected override State ReadState(UnityEngine.Camera camera) => new()
        {
            Enabled = camera.enabled,
            Camera = camera,
            NearClipPlane = camera.nearClipPlane,
            FarClipPlane = camera.farClipPlane,
            FieldOfView = camera.fieldOfView,
            RenderingPath = camera.renderingPath,
            AllowHdr = camera.allowHDR,
            AllowMsaa = camera.allowMSAA,
            AllowDynamicResolution = camera.allowDynamicResolution,
            ForceIntoRenderTexture = camera.forceIntoRenderTexture,
            Orthographic = camera.orthographic,
            OrthographicSize = camera.orthographicSize,
            OpaqueSortMode = camera.opaqueSortMode,
            TransparencySortMode = camera.transparencySortMode,
            TransparencySortAxis = camera.transparencySortAxis,
            Depth = camera.depth,
            Aspect = camera.aspect,
            CullingMask = camera.cullingMask,
            EventMask = camera.eventMask,
            LayerCullSpherical = camera.layerCullSpherical,
            CameraType = camera.cameraType,
            UseOcclusionCulling = camera.useOcclusionCulling,
            BackgroundColor = camera.backgroundColor,
            ClearFlags = camera.clearFlags,
            DepthTextureMode = camera.depthTextureMode,
            ClearStencilAfterLightingPass = camera.clearStencilAfterLightingPass,
            UsePhysicalProperties = camera.usePhysicalProperties,
            SensorSize = camera.sensorSize,
            LensShift = camera.lensShift,
            FocalLength = camera.focalLength,
            GateFit = camera.gateFit,
            Rect = camera.rect,
            PixelRect = camera.pixelRect,
            TargetTexture = camera.targetTexture,
            TargetDisplay = camera.targetDisplay,
            UseJitteredProjectionMatrixForTransparentRendering =
                camera.useJitteredProjectionMatrixForTransparentRendering,
            StereoSeparation = camera.stereoSeparation,
            StereoConvergence = camera.stereoConvergence,
            StereoTargetEye = camera.stereoTargetEye
        };

        protected override void WriteChanges(bool full, ref State r, in State c, UpdateSampleBuilder sample,
            RecorderContext ctx)
        {
            if (full)
            {
                var camera = c.Camera;
                sample.Get().LayerCullDistances = new CameraLayerCullDistances();
                sample.Get().LayerCullDistances.Distances.AddRange(camera.layerCullDistances);
                sample.Get().CullingMatrix = camera.cullingMatrix.ToPayload();
                sample.Get().WorldToCameraMatrix = camera.worldToCameraMatrix.ToPayload();
                sample.Get().ProjectionMatrix = camera.projectionMatrix.ToPayload();
                sample.Get().NonJitteredProjectionMatrix = camera.nonJitteredProjectionMatrix.ToPayload();
            }

            if (StateDiff.Take(full, ref r.Enabled, c.Enabled))
                sample.Get().Enabled = c.Enabled;
            if (StateDiff.Take(full, ref r.NearClipPlane, c.NearClipPlane))
                sample.Get().NearClipPlane = c.NearClipPlane;
            if (StateDiff.Take(full, ref r.FarClipPlane, c.FarClipPlane))
                sample.Get().FarClipPlane = c.FarClipPlane;
            if (StateDiff.Take(full, ref r.FieldOfView, c.FieldOfView))
                sample.Get().FieldOfView = c.FieldOfView;
            if (StateDiff.Take(full, ref r.RenderingPath, c.RenderingPath))
                sample.Get().RenderingPath = c.RenderingPath.ToPayload();
            if (StateDiff.Take(full, ref r.AllowHdr, c.AllowHdr))
                sample.Get().AllowHdr = c.AllowHdr;
            if (StateDiff.Take(full, ref r.AllowMsaa, c.AllowMsaa))
                sample.Get().AllowMsaa = c.AllowMsaa;
            if (StateDiff.Take(full, ref r.AllowDynamicResolution, c.AllowDynamicResolution))
                sample.Get().AllowDynamicResolution = c.AllowDynamicResolution;
            if (StateDiff.Take(full, ref r.ForceIntoRenderTexture, c.ForceIntoRenderTexture))
                sample.Get().ForceIntoRenderTexture = c.ForceIntoRenderTexture;
            if (StateDiff.Take(full, ref r.Orthographic, c.Orthographic))
                sample.Get().Orthographic = c.Orthographic;
            if (StateDiff.Take(full, ref r.OrthographicSize, c.OrthographicSize))
                sample.Get().OrthographicSize = c.OrthographicSize;
            if (StateDiff.Take(full, ref r.OpaqueSortMode, c.OpaqueSortMode))
                sample.Get().OpaqueSortMode = c.OpaqueSortMode.ToPayload();
            if (StateDiff.Take(full, ref r.TransparencySortMode, c.TransparencySortMode))
                sample.Get().TransparencySortMode = c.TransparencySortMode.ToPayload();
            if (StateDiff.Take(full, ref r.TransparencySortAxis, c.TransparencySortAxis))
                sample.Get().TransparencySortAxis = c.TransparencySortAxis.ToPayload();
            if (StateDiff.Take(full, ref r.Depth, c.Depth))
                sample.Get().Depth = c.Depth;
            if (StateDiff.Take(full, ref r.Aspect, c.Aspect))
                sample.Get().Aspect = c.Aspect;
            if (StateDiff.Take(full, ref r.CullingMask, c.CullingMask))
                sample.Get().CullingMask = c.CullingMask;
            if (StateDiff.Take(full, ref r.EventMask, c.EventMask))
                sample.Get().EventMask = c.EventMask;
            if (StateDiff.Take(full, ref r.LayerCullSpherical, c.LayerCullSpherical))
                sample.Get().LayerCullSpherical = c.LayerCullSpherical;
            if (StateDiff.Take(full, ref r.CameraType, c.CameraType))
                sample.Get().CameraType = (uint)c.CameraType;
            if (StateDiff.Take(full, ref r.UseOcclusionCulling, c.UseOcclusionCulling))
                sample.Get().UseOcclusionCulling = c.UseOcclusionCulling;
            if (StateDiff.Take(full, ref r.BackgroundColor, c.BackgroundColor))
                sample.Get().BackgroundColor = c.BackgroundColor.ToPayload();
            if (StateDiff.Take(full, ref r.ClearFlags, c.ClearFlags))
                sample.Get().ClearFlags = (uint)c.ClearFlags;
            if (StateDiff.Take(full, ref r.DepthTextureMode, c.DepthTextureMode))
                sample.Get().DepthTextureMode = (uint)c.DepthTextureMode;
            if (StateDiff.Take(full, ref r.ClearStencilAfterLightingPass, c.ClearStencilAfterLightingPass))
                sample.Get().ClearStencilAfterLightingPass = c.ClearStencilAfterLightingPass;
            if (StateDiff.Take(full, ref r.UsePhysicalProperties, c.UsePhysicalProperties))
                sample.Get().UsePhysicalProperties = c.UsePhysicalProperties;
            if (StateDiff.Take(full, ref r.SensorSize, c.SensorSize))
                sample.Get().SensorSize = c.SensorSize.ToPayload();
            if (StateDiff.Take(full, ref r.LensShift, c.LensShift))
                sample.Get().LensShift = c.LensShift.ToPayload();
            if (StateDiff.Take(full, ref r.FocalLength, c.FocalLength))
                sample.Get().FocalLength = c.FocalLength;
            if (StateDiff.Take(full, ref r.GateFit, c.GateFit))
                sample.Get().GateFit = c.GateFit.ToPayload();
            if (StateDiff.Take(full, ref r.Rect, c.Rect))
                sample.Get().Rect = c.Rect.ToPayload();
            if (StateDiff.Take(full, ref r.PixelRect, c.PixelRect))
                sample.Get().PixelRect = c.PixelRect.ToPayload();
            if (StateDiff.Take(full, ref r.TargetTexture, c.TargetTexture))
                sample.Get().TargetTexture = ctx.GetAssetIdentifierPayload(c.TargetTexture);
            if (StateDiff.Take(full, ref r.TargetDisplay, c.TargetDisplay))
                sample.Get().TargetDisplay = c.TargetDisplay;
            if (StateDiff.Take(full, ref r.UseJitteredProjectionMatrixForTransparentRendering,
                    c.UseJitteredProjectionMatrixForTransparentRendering))
                sample.Get().UseJitteredProjectionMatrixForTransparentRendering =
                    c.UseJitteredProjectionMatrixForTransparentRendering;
            if (StateDiff.Take(full, ref r.StereoSeparation, c.StereoSeparation))
                sample.Get().StereoSeparation = c.StereoSeparation;
            if (StateDiff.Take(full, ref r.StereoConvergence, c.StereoConvergence))
                sample.Get().StereoConvergence = c.StereoConvergence;
            if (StateDiff.Take(full, ref r.StereoTargetEye, c.StereoTargetEye))
                sample.Get().StereoTargetEye = c.StereoTargetEye.ToPayload();
        }
    }
}
