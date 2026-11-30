using System.Collections.Generic;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Sample.Unity;
using UnityEngine.Scripting;
using CameraSafeRef = PLUME.Core.Object.SafeRef.IComponentSafeRef<UnityEngine.Camera>;
using static PLUME.Core.Utils.SampleUtils;

namespace PLUME.Base.Module.Unity.Camera
{
    [Preserve]
    public class CameraRecorderModule : ComponentRecorderModule<UnityEngine.Camera, CameraFrameData>
    {
        private readonly Dictionary<CameraSafeRef, CameraCreate> _createSamples = new();
        private readonly Dictionary<CameraSafeRef, CameraDestroy> _destroySamples = new();
        private readonly Dictionary<CameraSafeRef, CameraUpdate> _updateSamples = new();

        // Last recorded output size of each camera: it changes with the window (or the XR display), and the viewer
        // reproduces it.
        private readonly RecordedObjectStates<UnityEngine.Rect> _pixelRects;

        public CameraRecorderModule()
        {
            _pixelRects = CreateObjectStates<UnityEngine.Rect>();
        }

        protected override void OnObjectMarkedCreated(CameraSafeRef objSafeRef, RecorderContext ctx)
        {
            base.OnObjectMarkedCreated(objSafeRef, ctx);
            
            var camera = objSafeRef.Component;
            var updateSample = GetOrCreateUpdateSample(objSafeRef);
            updateSample.NearClipPlane = camera.nearClipPlane;
            updateSample.FarClipPlane = camera.farClipPlane;
            updateSample.FieldOfView = camera.fieldOfView;
            updateSample.RenderingPath = camera.renderingPath.ToPayload();
            updateSample.AllowHdr = camera.allowHDR;
            updateSample.AllowMsaa = camera.allowMSAA;
            updateSample.AllowDynamicResolution = camera.allowDynamicResolution;
            updateSample.ForceIntoRenderTexture = camera.forceIntoRenderTexture;
            updateSample.Orthographic = camera.orthographic;
            updateSample.OrthographicSize = camera.orthographicSize;
            updateSample.OpaqueSortMode = camera.opaqueSortMode.ToPayload();
            updateSample.TransparencySortMode = camera.transparencySortMode.ToPayload();
            updateSample.TransparencySortAxis = camera.transparencySortAxis.ToPayload();
            updateSample.Depth = camera.depth;
            updateSample.Aspect = camera.aspect;
            updateSample.CullingMask = camera.cullingMask;
            updateSample.EventMask = camera.eventMask;
            updateSample.LayerCullSpherical = camera.layerCullSpherical;
            updateSample.CameraType = (uint) camera.cameraType;
            updateSample.LayerCullDistances = new CameraLayerCullDistances();
            updateSample.LayerCullDistances.Distances.AddRange(camera.layerCullDistances);
            updateSample.UseOcclusionCulling = camera.useOcclusionCulling;
            updateSample.CullingMatrix = camera.cullingMatrix.ToPayload();
            updateSample.BackgroundColor = camera.backgroundColor.ToPayload();
            updateSample.ClearFlags = (uint) camera.clearFlags;
            updateSample.DepthTextureMode = (uint) camera.depthTextureMode;
            updateSample.ClearStencilAfterLightingPass = camera.clearStencilAfterLightingPass;
            updateSample.UsePhysicalProperties = camera.usePhysicalProperties;
            updateSample.SensorSize = camera.sensorSize.ToPayload();
            updateSample.LensShift = camera.lensShift.ToPayload();
            updateSample.FocalLength = camera.focalLength;
            updateSample.GateFit = camera.gateFit.ToPayload();
            updateSample.Rect = camera.rect.ToPayload();
            updateSample.PixelRect = camera.pixelRect.ToPayload();
            if (TryGetRecordedObjectIndex(objSafeRef.Identifier, out var index))
                _pixelRects.Set(index, camera.pixelRect);
            updateSample.TargetTexture = GetAssetIdentifierPayload(camera.targetTexture);
            updateSample.TargetDisplay = camera.targetDisplay;
            updateSample.WorldToCameraMatrix = camera.worldToCameraMatrix.ToPayload();
            updateSample.ProjectionMatrix = camera.projectionMatrix.ToPayload();
            updateSample.NonJitteredProjectionMatrix = camera.nonJitteredProjectionMatrix.ToPayload();
            updateSample.UseJitteredProjectionMatrixForTransparentRendering =
                camera.useJitteredProjectionMatrixForTransparentRendering;
            updateSample.StereoSeparation = camera.stereoSeparation;
            updateSample.StereoConvergence = camera.stereoConvergence;
            updateSample.StereoTargetEye = camera.stereoTargetEye.ToPayload();
            _createSamples[objSafeRef] = new CameraCreate
            {
                Component = GetComponentIdentifierPayload(objSafeRef)
            };
        }

        protected override void OnObjectMarkedDestroyed(CameraSafeRef objSafeRef, RecorderContext ctx)
        {
            base.OnObjectMarkedDestroyed(objSafeRef, ctx);
            _destroySamples[objSafeRef] = new CameraDestroy { Component = GetComponentIdentifierPayload(objSafeRef) };
        }

        private CameraUpdate GetOrCreateUpdateSample(CameraSafeRef objSafeRef)
        {
            if (_updateSamples.TryGetValue(objSafeRef, out var sample))
                return sample;
            sample = new CameraUpdate { Component = GetComponentIdentifierPayload(objSafeRef) };
            _updateSamples[objSafeRef] = sample;
            return sample;
        }

        protected override CameraFrameData CollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            // ReSharper disable once ForCanBeConvertedToForeach
            for (var i = 0; i < RecordedComponents.Count; i++)
            {
                var objSafeRef = RecordedComponents[i];
                var camera = objSafeRef.Component;

                // Destroyed in this frame, not removed yet.
                if (camera == null)
                    continue;

                var pixelRect = camera.pixelRect;

                if (_pixelRects.TryGet(i, out var last) && last == pixelRect)
                    continue;

                var updateSample = GetOrCreateUpdateSample(objSafeRef);
                updateSample.PixelRect = pixelRect.ToPayload();
                updateSample.Aspect = camera.aspect;
                _pixelRects.Set(i, pixelRect);
            }

            var frameData = CameraFrameData.Pool.Get();
            frameData.AddCreateSamples(_createSamples.Values);
            frameData.AddDestroySamples(_destroySamples.Values);
            frameData.AddUpdateSamples(_updateSamples.Values);
            return frameData;
        }

        protected override void AfterCollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            base.AfterCollectFrameData(frameInfo, ctx);
            _createSamples.Clear();
            _destroySamples.Clear();
            _updateSamples.Clear();
        }
    }
}