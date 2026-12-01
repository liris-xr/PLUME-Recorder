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

            SkinnedMeshRendererHooks.OnRootBoneChanged += (mr, rootBone) => OnRootBoneChanged(mr, rootBone, ctx);
            SkinnedMeshRendererHooks.OnBonesChanged += (mr, bones) => OnBonesChanged(mr, bones, ctx);
            SkinnedMeshRendererHooks.OnSharedMeshChanged += (mr, mesh) => OnSharedMeshChanged(mr, mesh, ctx);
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
            updateSample.Bones = new SkinnedMeshRendererUpdate.Types.Bones();

            if (objSafeRef.Component.bones != null)
            {
                foreach (var bone in objSafeRef.Component.bones)
                {
                    var boneRef = ctx.SafeRefProvider.GetOrCreateComponentSafeRef(bone);
                    updateSample.Bones.Ids.Add(GetComponentIdentifierPayload(boneRef));
                }
            }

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
            if (!ctx.IsRecordingWith(this))
                return;

            var objSafeRef = ctx.SafeRefProvider.GetOrCreateComponentSafeRef(skinnedMeshRenderer);

            if (!IsRecordingObject(objSafeRef))
                return;

            var rootBoneSafeRef = ctx.SafeRefProvider.GetOrCreateComponentSafeRef(rootBone);

            var updateSample = _samples.Update(objSafeRef);
            updateSample.RootBone = GetComponentIdentifierPayload(rootBoneSafeRef);
        }

        private void OnSharedMeshChanged(SkinnedMeshRenderer skinnedMeshRenderer, Mesh mesh, RecorderContext ctx)
        {
            if (!ctx.IsRecordingWith(this))
                return;

            var objSafeRef = ctx.SafeRefProvider.GetOrCreateComponentSafeRef(skinnedMeshRenderer);

            if (!IsRecordingObject(objSafeRef))
                return;

            _samples.Update(objSafeRef).Mesh =
                GetAssetIdentifierPayload(ctx.SafeRefProvider.GetOrCreateAssetSafeRef(mesh));
        }

        private void OnBonesChanged(SkinnedMeshRenderer skinnedMeshRenderer,
            IEnumerable<UnityEngine.Transform> bones,
            RecorderContext ctx)
        {
            if (!ctx.IsRecordingWith(this))
                return;

            var objSafeRef = ctx.SafeRefProvider.GetOrCreateComponentSafeRef(skinnedMeshRenderer);

            if (!IsRecordingObject(objSafeRef))
                return;

            var updateSample = _samples.Update(objSafeRef);
            updateSample.Bones = new SkinnedMeshRendererUpdate.Types.Bones();

            foreach (var bone in bones)
            {
                var boneSafeRef = ctx.SafeRefProvider.GetOrCreateComponentSafeRef(bone);
                updateSample.Bones.Ids.Add(GetComponentIdentifierPayload(boneSafeRef));
            }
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