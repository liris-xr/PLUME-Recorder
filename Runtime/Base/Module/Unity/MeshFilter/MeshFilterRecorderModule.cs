using Google.Protobuf.WellKnownTypes;
using PLUME.Base.Hooks;
using PLUME.Base.Module.Unity.Common;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Sample.Unity;
using UnityEngine;
using UnityEngine.Scripting;
using static PLUME.Core.Utils.SampleUtils;
using MeshFilterSafeRef = PLUME.Core.Object.SafeRef.IComponentSafeRef<UnityEngine.MeshFilter>;
using MeshFilterFrameData = PLUME.Base.Module.Unity.Common.ComponentFrameData<PLUME.Sample.Unity.MeshFilterCreate,
    PLUME.Sample.Unity.MeshFilterDestroy, PLUME.Sample.Unity.MeshFilterUpdate, Google.Protobuf.WellKnownTypes.Empty>;

namespace PLUME.Base.Module.Unity.MeshFilter
{
    [Preserve]
    public class MeshFilterRecorderModule : ComponentRecorderModule<UnityEngine.MeshFilter, MeshFilterFrameData>
    {
        private readonly FrameSamples<MeshFilterSafeRef, MeshFilterCreate, MeshFilterDestroy, MeshFilterUpdate, Empty>
            _samples = new(objSafeRef =>
                new MeshFilterUpdate { Component = GetComponentIdentifierPayload(objSafeRef) });

        protected override void OnCreate(RecorderContext ctx)
        {
            base.OnCreate(ctx);
            Subscribe<UnityEngine.MeshFilter, Mesh>(
                h => MeshFilterHooks.OnMeshChanged += h.Invoke, h => MeshFilterHooks.OnMeshChanged -= h.Invoke,
                (mf, mesh) => OnMeshChanged(mf, mesh, ctx));
            Subscribe<UnityEngine.MeshFilter, Mesh>(
                h => MeshFilterHooks.OnSharedMeshChanged += h.Invoke,
                h => MeshFilterHooks.OnSharedMeshChanged -= h.Invoke,
                (mf, mesh) => OnMeshChanged(mf, mesh, ctx));

            // Saved even when not recording, as the meshes may be recorded later.
            Subscribe<System.Collections.Generic.IReadOnlyList<UnityEngine.MeshFilter>>(
                h => StaticBatchingHooks.OnCombining += h.Invoke, h => StaticBatchingHooks.OnCombining -= h.Invoke,
                StaticBatchedMeshes.Capture, whileNotRecording: true);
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

            _samples.Create(objSafeRef, new MeshFilterCreate { Component = GetComponentIdentifierPayload(objSafeRef) });
            _samples.Update(objSafeRef).Mesh = GetAssetIdentifierPayload(meshAssetSafeRef);
        }

        protected override void OnObjectMarkedDestroyed(MeshFilterSafeRef objSafeRef, RecorderContext ctx)
        {
            base.OnObjectMarkedDestroyed(objSafeRef, ctx);
            _samples.Destroy(objSafeRef,
                new MeshFilterDestroy { Component = GetComponentIdentifierPayload(objSafeRef) });
        }

        /// <summary>
        /// This method is called when the <see cref="MeshFilter.sharedMesh"/> or <see cref="MeshFilter.mesh"/> is set
        /// or when the <see cref="MeshFilter.mesh"/> property is queried, which might result in a mesh instantiation
        /// (cf. https://docs.unity3d.com/ScriptReference/MeshFilter-mesh.html).
        /// </summary>
        private void OnMeshChanged(UnityEngine.MeshFilter meshFilter, Mesh mesh, RecorderContext ctx)
        {
            if (!TryGetRecorded(meshFilter, ctx, out var objSafeRef))
                return;
            
            var meshAssetSafeRef = ctx.SafeRefProvider.GetOrCreateAssetSafeRef(mesh);
            _samples.Update(objSafeRef).Mesh = GetAssetIdentifierPayload(meshAssetSafeRef);
        }

        protected override MeshFilterFrameData CollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            var frameData = MeshFilterFrameData.Pool.Get();
            _samples.CopyTo(frameData);
            return frameData;
        }

        protected override void OnStopRecording(RecorderContext ctx)
        {
            base.OnStopRecording(ctx);
            _samples.Clear();
        }

        protected override void AfterCollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            base.AfterCollectFrameData(frameInfo, ctx);
            _samples.Clear();
        }
    }
}