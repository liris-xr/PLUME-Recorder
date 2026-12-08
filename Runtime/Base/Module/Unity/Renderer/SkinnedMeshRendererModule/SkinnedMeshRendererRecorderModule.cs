using PLUME.Base.Module.Unity.Common;
using Google.Protobuf.WellKnownTypes;
using System.Collections.Generic;
using PLUME.Base.Hooks;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Sample.Unity;
using UnityEngine;
using UnityEngine.Scripting;
using static PLUME.Core.Utils.SampleUtils;
using SkinnedMeshRendererSafeRef = PLUME.Core.Object.SafeRef.IComponentSafeRef<UnityEngine.SkinnedMeshRenderer>;
using SkinnedMeshRendererFrameData = PLUME.Base.Module.Unity.Common.ComponentFrameData<
    PLUME.Sample.Unity.SkinnedMeshRendererCreate,
    PLUME.Sample.Unity.SkinnedMeshRendererDestroy,
    PLUME.Sample.Unity.SkinnedMeshRendererUpdate,
    Google.Protobuf.WellKnownTypes.Empty>;

namespace PLUME.Base.Module.Unity.Renderer.SkinnedMeshRendererModule
{
    [Preserve]
    public class
        SkinnedMeshRendererRecorderModule : ComponentRecorderModule<SkinnedMeshRenderer, SkinnedMeshRendererFrameData>
    {
        private readonly FrameSamples<SkinnedMeshRendererSafeRef, SkinnedMeshRendererCreate, SkinnedMeshRendererDestroy,
            SkinnedMeshRendererUpdate, Empty> _samples =
            new(objSafeRef => new SkinnedMeshRendererUpdate { Component = GetComponentIdentifierPayload(objSafeRef) });

        protected override void OnCreate(RecorderContext ctx)
        {
            base.OnCreate(ctx);

            Subscribe<SkinnedMeshRenderer, UnityEngine.Transform>(
                h => SkinnedMeshRendererHooks.OnRootBoneChanged += h.Invoke,
                h => SkinnedMeshRendererHooks.OnRootBoneChanged -= h.Invoke,
                (mr, rootBone) => OnRootBoneChanged(mr, rootBone, ctx));
            Subscribe<SkinnedMeshRenderer, IEnumerable<UnityEngine.Transform>>(
                h => SkinnedMeshRendererHooks.OnBonesChanged += h.Invoke,
                h => SkinnedMeshRendererHooks.OnBonesChanged -= h.Invoke,
                (mr, bones) => OnBonesChanged(mr, bones, ctx));
            Subscribe<SkinnedMeshRenderer, Mesh>(
                h => SkinnedMeshRendererHooks.OnSharedMeshChanged += h.Invoke,
                h => SkinnedMeshRendererHooks.OnSharedMeshChanged -= h.Invoke,
                (mr, mesh) => OnSharedMeshChanged(mr, mesh, ctx));
            // Blend shape weights are recorded on a dedicated allocation-free stream by
            // SkinnedMeshRendererBlendShapeRecorderModule.
        }

        protected override void OnObjectMarkedCreated(SkinnedMeshRendererSafeRef objSafeRef, RecorderContext ctx)
        {
            base.OnObjectMarkedCreated(objSafeRef, ctx);

            var meshSafeRef = ctx.SafeRefProvider.GetOrCreateAssetSafeRef(objSafeRef.Component.sharedMesh);
            var rootBoneRef = ctx.SafeRefProvider.GetOrCreateComponentSafeRef(objSafeRef.Component.rootBone);

            var updateSample = _samples.Update(objSafeRef);
            updateSample.Mesh = GetAssetIdentifierPayload(meshSafeRef);

            updateSample.RootBone = GetComponentIdentifierPayload(rootBoneRef);
            // A copy of the bones at each read.
            updateSample.Bones = ToPayload(objSafeRef.Component.bones, ctx);

            _samples.Create(objSafeRef, new SkinnedMeshRendererCreate
                { Component = GetComponentIdentifierPayload(objSafeRef) });
        }

        protected override void OnObjectMarkedDestroyed(SkinnedMeshRendererSafeRef objSafeRef, RecorderContext ctx)
        {
            base.OnObjectMarkedDestroyed(objSafeRef, ctx);

            _samples.Destroy(objSafeRef, new SkinnedMeshRendererDestroy
                { Component = GetComponentIdentifierPayload(objSafeRef) });
        }

        private void OnRootBoneChanged(SkinnedMeshRenderer skinnedMeshRenderer, UnityEngine.Transform rootBone,
            RecorderContext ctx)
        {
            if (!TryGetRecorded(skinnedMeshRenderer, ctx, out var objSafeRef))
                return;

            var rootBoneSafeRef = ctx.SafeRefProvider.GetOrCreateComponentSafeRef(rootBone);

            var updateSample = _samples.Update(objSafeRef);
            updateSample.RootBone = GetComponentIdentifierPayload(rootBoneSafeRef);
        }

        private void OnSharedMeshChanged(SkinnedMeshRenderer skinnedMeshRenderer, Mesh mesh, RecorderContext ctx)
        {
            if (!TryGetRecorded(skinnedMeshRenderer, ctx, out var objSafeRef))
                return;

            _samples.Update(objSafeRef).Mesh =
                GetAssetIdentifierPayload(ctx.SafeRefProvider.GetOrCreateAssetSafeRef(mesh));
        }

        private void OnBonesChanged(SkinnedMeshRenderer skinnedMeshRenderer,
            IEnumerable<UnityEngine.Transform> bones,
            RecorderContext ctx)
        {
            if (!TryGetRecorded(skinnedMeshRenderer, ctx, out var objSafeRef))
                return;

            _samples.Update(objSafeRef).Bones = ToPayload(bones, ctx);
        }

        private static SkinnedMeshRendererUpdate.Types.Bones ToPayload(IEnumerable<UnityEngine.Transform> bones,
            RecorderContext ctx)
        {
            var payload = new SkinnedMeshRendererUpdate.Types.Bones();
            if (bones == null)
                return payload;

            foreach (var bone in bones)
                payload.Ids.Add(GetComponentIdentifierPayload(ctx.SafeRefProvider.GetOrCreateComponentSafeRef(bone)));
            return payload;
        }


        protected override SkinnedMeshRendererFrameData CollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            var frameData = SkinnedMeshRendererFrameData.Pool.Get();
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