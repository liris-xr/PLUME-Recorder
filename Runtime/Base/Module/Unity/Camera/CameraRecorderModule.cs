using Google.Protobuf.WellKnownTypes;
using PLUME.Base.Module.Unity.Common;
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

        protected override bool ChangedWithoutNotification(in State previous) =>
            previous.Camera != null && previous.Camera.pixelRect != previous.PixelRect;

        protected override State ReadState(UnityEngine.Camera camera) => new()
        {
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

        protected override void WriteChanges(bool has, in State p, in State c, UpdateSampleBuilder sample)
        {
            if (!has)
            {
                var camera = c.Camera;
                sample.Get().LayerCullDistances = new CameraLayerCullDistances();
                sample.Get().LayerCullDistances.Distances.AddRange(camera.layerCullDistances);
                sample.Get().CullingMatrix = camera.cullingMatrix.ToPayload();
                sample.Get().WorldToCameraMatrix = camera.worldToCameraMatrix.ToPayload();
                sample.Get().ProjectionMatrix = camera.projectionMatrix.ToPayload();
                sample.Get().NonJitteredProjectionMatrix = camera.nonJitteredProjectionMatrix.ToPayload();
            }

            if (StateDiff.Changed(has, p.NearClipPlane, c.NearClipPlane))
                sample.Get().NearClipPlane = c.NearClipPlane;
            if (StateDiff.Changed(has, p.FarClipPlane, c.FarClipPlane))
                sample.Get().FarClipPlane = c.FarClipPlane;
            if (StateDiff.Changed(has, p.FieldOfView, c.FieldOfView))
                sample.Get().FieldOfView = c.FieldOfView;
            if (StateDiff.Changed(has, (int)p.RenderingPath, (int)c.RenderingPath))
                sample.Get().RenderingPath = c.RenderingPath.ToPayload();
            if (StateDiff.Changed(has, p.AllowHdr, c.AllowHdr))
                sample.Get().AllowHdr = c.AllowHdr;
            if (StateDiff.Changed(has, p.AllowMsaa, c.AllowMsaa))
                sample.Get().AllowMsaa = c.AllowMsaa;
            if (StateDiff.Changed(has, p.AllowDynamicResolution, c.AllowDynamicResolution))
                sample.Get().AllowDynamicResolution = c.AllowDynamicResolution;
            if (StateDiff.Changed(has, p.ForceIntoRenderTexture, c.ForceIntoRenderTexture))
                sample.Get().ForceIntoRenderTexture = c.ForceIntoRenderTexture;
            if (StateDiff.Changed(has, p.Orthographic, c.Orthographic))
                sample.Get().Orthographic = c.Orthographic;
            if (StateDiff.Changed(has, p.OrthographicSize, c.OrthographicSize))
                sample.Get().OrthographicSize = c.OrthographicSize;
            if (StateDiff.Changed(has, (int)p.OpaqueSortMode, (int)c.OpaqueSortMode))
                sample.Get().OpaqueSortMode = c.OpaqueSortMode.ToPayload();
            if (StateDiff.Changed(has, (int)p.TransparencySortMode, (int)c.TransparencySortMode))
                sample.Get().TransparencySortMode = c.TransparencySortMode.ToPayload();
            if (StateDiff.Changed(has, p.TransparencySortAxis, c.TransparencySortAxis))
                sample.Get().TransparencySortAxis = c.TransparencySortAxis.ToPayload();
            if (StateDiff.Changed(has, p.Depth, c.Depth))
                sample.Get().Depth = c.Depth;
            if (StateDiff.Changed(has, p.Aspect, c.Aspect))
                sample.Get().Aspect = c.Aspect;
            if (StateDiff.Changed(has, p.CullingMask, c.CullingMask))
                sample.Get().CullingMask = c.CullingMask;
            if (StateDiff.Changed(has, p.EventMask, c.EventMask))
                sample.Get().EventMask = c.EventMask;
            if (StateDiff.Changed(has, p.LayerCullSpherical, c.LayerCullSpherical))
                sample.Get().LayerCullSpherical = c.LayerCullSpherical;
            if (StateDiff.Changed(has, (int)p.CameraType, (int)c.CameraType))
                sample.Get().CameraType = (uint)c.CameraType;
            if (StateDiff.Changed(has, p.UseOcclusionCulling, c.UseOcclusionCulling))
                sample.Get().UseOcclusionCulling = c.UseOcclusionCulling;
            if (StateDiff.Changed(has, p.BackgroundColor, c.BackgroundColor))
                sample.Get().BackgroundColor = c.BackgroundColor.ToPayload();
            if (StateDiff.Changed(has, (int)p.ClearFlags, (int)c.ClearFlags))
                sample.Get().ClearFlags = (uint)c.ClearFlags;
            if (StateDiff.Changed(has, (int)p.DepthTextureMode, (int)c.DepthTextureMode))
                sample.Get().DepthTextureMode = (uint)c.DepthTextureMode;
            if (StateDiff.Changed(has, p.ClearStencilAfterLightingPass, c.ClearStencilAfterLightingPass))
                sample.Get().ClearStencilAfterLightingPass = c.ClearStencilAfterLightingPass;
            if (StateDiff.Changed(has, p.UsePhysicalProperties, c.UsePhysicalProperties))
                sample.Get().UsePhysicalProperties = c.UsePhysicalProperties;
            if (StateDiff.Changed(has, p.SensorSize, c.SensorSize))
                sample.Get().SensorSize = c.SensorSize.ToPayload();
            if (StateDiff.Changed(has, p.LensShift, c.LensShift))
                sample.Get().LensShift = c.LensShift.ToPayload();
            if (StateDiff.Changed(has, p.FocalLength, c.FocalLength))
                sample.Get().FocalLength = c.FocalLength;
            if (StateDiff.Changed(has, (int)p.GateFit, (int)c.GateFit))
                sample.Get().GateFit = c.GateFit.ToPayload();
            if (StateDiff.Changed(has, p.Rect, c.Rect))
                sample.Get().Rect = c.Rect.ToPayload();
            if (StateDiff.Changed(has, p.PixelRect, c.PixelRect))
                sample.Get().PixelRect = c.PixelRect.ToPayload();
            if (StateDiff.Changed(has, p.TargetTexture, c.TargetTexture))
                sample.Get().TargetTexture = GetAssetIdentifierPayload(c.TargetTexture);
            if (StateDiff.Changed(has, p.TargetDisplay, c.TargetDisplay))
                sample.Get().TargetDisplay = c.TargetDisplay;
            if (StateDiff.Changed(has, p.UseJitteredProjectionMatrixForTransparentRendering,
                    c.UseJitteredProjectionMatrixForTransparentRendering))
                sample.Get().UseJitteredProjectionMatrixForTransparentRendering =
                    c.UseJitteredProjectionMatrixForTransparentRendering;
            if (StateDiff.Changed(has, p.StereoSeparation, c.StereoSeparation))
                sample.Get().StereoSeparation = c.StereoSeparation;
            if (StateDiff.Changed(has, p.StereoConvergence, c.StereoConvergence))
                sample.Get().StereoConvergence = c.StereoConvergence;
            if (StateDiff.Changed(has, (int)p.StereoTargetEye, (int)c.StereoTargetEye))
                sample.Get().StereoTargetEye = c.StereoTargetEye.ToPayload();
        }
    }
}
