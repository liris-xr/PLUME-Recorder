using System.Collections.Generic;
using PLUME.Base.Hooks;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Sample.Unity;
using UnityEngine;
using UnityEngine.Scripting;
using static PLUME.Core.Utils.SampleUtils;
using MeshFilterSafeRef = PLUME.Core.Object.SafeRef.IComponentSafeRef<UnityEngine.MeshFilter>;

namespace PLUME.Base.Module.Unity.MeshFilter
{
    [Preserve]
    public class MeshFilterRecorderModule : ComponentRecorderModule<UnityEngine.MeshFilter, MeshFilterFrameData>
    {
        private readonly Dictionary<MeshFilterSafeRef, MeshFilterCreate> _createSamples = new();
        private readonly Dictionary<MeshFilterSafeRef, MeshFilterDestroy> _destroySamples = new();
        private readonly Dictionary<MeshFilterSafeRef, MeshFilterUpdate> _updateSamples = new();

        protected override void OnCreate(RecorderContext ctx)
        {
            base.OnCreate(ctx);
            MeshFilterHooks.OnMeshChanged += (mf, mesh) => OnMeshChanged(mf, mesh, ctx);
            MeshFilterHooks.OnSharedMeshChanged += (mf, mesh) => OnMeshChanged(mf, mesh, ctx);

            // Saved even when not recording, as the meshes may be recorded later.
            StaticBatchingHooks.OnCombining += StaticBatchedMeshes.Capture;
        }

        protected override void OnObjectMarkedCreated(MeshFilterSafeRef objSafeRef, RecorderContext ctx)
        {
            base.OnObjectMarkedCreated(objSafeRef, ctx);

            // Static batching replaces the mesh with a combined one, which is not an asset.
            var meshFilter = objSafeRef.Component;
            var mesh = StaticBatchedMeshes.TryGetOriginalMesh(meshFilter, out var originalMesh)
                ? originalMesh
                : meshFilter.sharedMesh;
            var meshAssetSafeRef = ctx.SafeRefProvider.GetOrCreateAssetSafeRef(mesh);

            var updateSample = GetOrCreateUpdateSample(objSafeRef);
            updateSample.Mesh = GetAssetIdentifierPayload(meshAssetSafeRef);
            _createSamples[objSafeRef] = new MeshFilterCreate { Component = GetComponentIdentifierPayload(objSafeRef) };
        }

        protected override void OnObjectMarkedDestroyed(MeshFilterSafeRef objSafeRef, RecorderContext ctx)
        {
            base.OnObjectMarkedDestroyed(objSafeRef, ctx);
            _destroySamples[objSafeRef] = new MeshFilterDestroy { Component = GetComponentIdentifierPayload(objSafeRef) };
        }

        /// <summary>
        /// This method is called when the <see cref="MeshFilter.sharedMesh"/> or <see cref="MeshFilter.mesh"/> is set
        /// or when the <see cref="MeshFilter.mesh"/> property is queried, which might result in a mesh instantiation
        /// (cf. https://docs.unity3d.com/ScriptReference/MeshFilter-mesh.html).
        /// </summary>
        private void OnMeshChanged(UnityEngine.MeshFilter meshFilter, Mesh mesh, RecorderContext ctx)
        {
            if (!ctx.IsRecordingWith(this))
                return;

            var objSafeRef = ctx.SafeRefProvider.GetOrCreateComponentSafeRef(meshFilter);

            if (!IsRecordingObject(objSafeRef))
                return;
            
            var meshAssetSafeRef = ctx.SafeRefProvider.GetOrCreateAssetSafeRef(mesh);
            var updateSample = GetOrCreateUpdateSample(objSafeRef);
            updateSample.Mesh = GetAssetIdentifierPayload(meshAssetSafeRef);
        }

        private MeshFilterUpdate GetOrCreateUpdateSample(MeshFilterSafeRef objSafeRef)
        {
            if (_updateSamples.TryGetValue(objSafeRef, out var sample))
                return sample;
            sample = new MeshFilterUpdate { Component = GetComponentIdentifierPayload(objSafeRef) };
            _updateSamples[objSafeRef] = sample;
            return sample;
        }

        protected override MeshFilterFrameData CollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            var frameData = MeshFilterFrameData.Pool.Get();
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