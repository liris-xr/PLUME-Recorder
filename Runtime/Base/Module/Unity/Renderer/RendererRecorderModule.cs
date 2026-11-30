using System.Collections.Generic;
using System.Linq;
using PLUME.Base.Hooks;
using PLUME.Base.Module.Unity.Common;
using PLUME.Core.Object.SafeRef;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Sample.Unity;
using UnityEngine;
using static PLUME.Core.Utils.SampleUtils;

namespace PLUME.Base.Module.Unity.Renderer
{
    public abstract class RendererRecorderModule<TR, TF> : ComponentRecorderModule<TR, TF>
        where TR : UnityEngine.Renderer where TF : IFrameData
    {
        // Update samples for the current frame and for each component, entries are only added when a property changes
        private readonly Dictionary<IComponentSafeRef<TR>, RendererUpdate> _updateSamples = new();

        // Last recorded enabled state per renderer. Scripts toggle it through the hooked setter, animators without
        // notification: the enabled state of renderers that can be animated is polled every frame.
        private readonly RecordedObjectStates<bool> _enabledStates;
        private readonly RecordedObjectStates<bool> _animated;

        protected RendererRecorderModule()
        {
            _enabledStates = CreateObjectStates<bool>();
            _animated = CreateObjectStates<bool>();
        }

        protected override void OnCreate(RecorderContext ctx)
        {
            base.OnCreate(ctx);

            RendererHooks.OnEnabledChanged += (r, _) => OnEnabledUpdate(r, ctx);
            RendererHooks.OnMaterialsChanged += (r, materials) => OnMaterialsChanged(r, materials, ctx);
            RendererHooks.OnSharedMaterialsChanged += (r, materials) => OnMaterialsChanged(r, materials, ctx);
            RendererHooks.OnProbesOrSortingChanged += r => OnProbesOrSortingChanged(r, ctx);
            GameObjectHooks.OnComponentAdded += (_, component) => OnComponentAdded(component, ctx);
        }

        protected override void OnStartRecordingObject(IComponentSafeRef<TR> objSafeRef, RecorderContext ctx)
        {
            base.OnStartRecordingObject(objSafeRef, ctx);

            if (TryGetRecordedObjectIndex(objSafeRef.Identifier, out var index))
                _animated[index] = AnimatedComponents.CanBeAnimated(objSafeRef.Component);
        }

        // Renderers under an animator added afterwards can be animated from now on.
        private void OnComponentAdded(Component component, RecorderContext ctx)
        {
            if (!AnimatedComponents.IsAnimator(component) || !ctx.IsRecordingWith(this))
                return;

            var recorded = RecordedComponents;
            for (var i = 0; i < recorded.Count; i++)
            {
                var renderer = recorded[i].Component;
                if (renderer != null && renderer.transform.IsChildOf(component.transform))
                    _animated[i] = true;
            }
        }

        protected override void OnObjectMarkedCreated(IComponentSafeRef<TR> objSafeRef, RecorderContext ctx)
        {
            base.OnObjectMarkedCreated(objSafeRef, ctx);

            var updateSample = GetOrCreateUpdateSample(objSafeRef);
            updateSample.Enabled = objSafeRef.Component.enabled;
            if (TryGetRecordedObjectIndex(objSafeRef.Identifier, out var index))
                _enabledStates.Set(index, updateSample.Enabled);
            updateSample.Materials = new RendererUpdate.Types.Materials();
            updateSample.LocalBounds = objSafeRef.Component.localBounds.ToPayload();
            updateSample.LightmapIndex = objSafeRef.Component.lightmapIndex;
            updateSample.LightmapScaleOffset = objSafeRef.Component.lightmapScaleOffset.ToPayload();
            updateSample.RealtimeLightmapIndex = objSafeRef.Component.realtimeLightmapIndex;
            updateSample.RealtimeLightmapScaleOffset = objSafeRef.Component.realtimeLightmapScaleOffset.ToPayload();
            WriteProbesAndSorting(objSafeRef.Component, updateSample);

            updateSample.Materials.Ids.AddRange(objSafeRef.Component.sharedMaterials.Select(m =>
                GetAssetIdentifierPayload(ctx.SafeRefProvider.GetOrCreateAssetSafeRef(m))));
        }

        protected override void BeforeCollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            base.BeforeCollectFrameData(frameInfo, ctx);

            var recorded = RecordedComponents;

            for (var i = 0; i < recorded.Count; i++)
            {
                if (!_animated[i])
                    continue;

                var objSafeRef = recorded[i];
                var renderer = objSafeRef.Component;

                if (renderer == null)
                    continue;

                var enabled = renderer.enabled;

                if (_enabledStates.TryGet(i, out var previous) && previous == enabled)
                    continue;

                GetOrCreateUpdateSample(objSafeRef).Enabled = enabled;
                _enabledStates.Set(i, enabled);
            }
        }

        protected IEnumerable<RendererUpdate> GetRendererUpdateSamples()
        {
            return _updateSamples.Values;
        }

        protected override void AfterCollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            base.AfterCollectFrameData(frameInfo, ctx);
            _updateSamples.Clear();
        }

        private RendererUpdate GetOrCreateUpdateSample(IComponentSafeRef<TR> objSafeRef)
        {
            if (_updateSamples.TryGetValue(objSafeRef, out var sample))
                return sample;
            _updateSamples[objSafeRef] = new RendererUpdate { Component = GetComponentIdentifierPayload(objSafeRef) };
            return _updateSamples[objSafeRef];
        }

        private static void WriteProbesAndSorting(TR renderer, RendererUpdate updateSample)
        {
            updateSample.LightProbeUsage = renderer.lightProbeUsage.ToPayload();
            updateSample.ReflectionProbeUsage = renderer.reflectionProbeUsage.ToPayload();
            updateSample.ProbeAnchor = GetComponentIdentifierPayload(renderer.probeAnchor);
            updateSample.SortingLayerId = renderer.sortingLayerID;
            updateSample.SortingOrder = renderer.sortingOrder;
        }

        private void OnProbesOrSortingChanged(UnityEngine.Renderer renderer, RecorderContext ctx)
        {
            if (renderer is not TR typedRenderer || !ctx.IsRecordingWith(this))
                return;

            var objSafeRef = ctx.SafeRefProvider.GetOrCreateComponentSafeRef(typedRenderer);

            if (IsRecordingObject(objSafeRef))
                WriteProbesAndSorting(typedRenderer, GetOrCreateUpdateSample(objSafeRef));
        }

        private void OnEnabledUpdate(UnityEngine.Renderer renderer, RecorderContext ctx)
        {
            if (renderer is not TR typedRenderer)
                return;

            if (!ctx.IsRecordingWith(this))
                return;

            var objSafeRef = ctx.SafeRefProvider.GetOrCreateComponentSafeRef(typedRenderer);

            if (!TryGetRecordedObjectIndex(objSafeRef.Identifier, out var index))
                return;

            var enabled = objSafeRef.Component.enabled;
            var updateSample = GetOrCreateUpdateSample(objSafeRef);
            updateSample.Enabled = enabled;
            _enabledStates.Set(index, enabled);
        }

        /// <summary>
        /// This method is called when the <see cref="SkinnedMeshRenderer.materials"/> or <see cref="SkinnedMeshRenderer.sharedMaterials"/> is set
        /// or when the <see cref="SkinnedMeshRenderer.materials"/> property is queried, which might result in a mesh instantiation
        /// (cf. https://docs.unity3d.com/ScriptReference/MeshFilter-mesh.html).
        /// </summary>
        private void OnMaterialsChanged(UnityEngine.Renderer renderer, IEnumerable<Material> materials,
            RecorderContext ctx)
        {
            if (renderer is not TR typedRenderer)
                return;

            if (!ctx.IsRecordingWith(this))
                return;

            var objSafeRef = ctx.SafeRefProvider.GetOrCreateComponentSafeRef(typedRenderer);

            if (!IsRecordingObject(objSafeRef))
                return;

            // When the material is instantiated (not shared with other renderers), the sharedMaterial property points to the
            // same instance as the material property. So we handle both cases at once.
            var materialsAssetSafeRefs = materials
                .Select(m => ctx.SafeRefProvider.GetOrCreateAssetSafeRef(m))
                .ToList();

            var updateSample = GetOrCreateUpdateSample(objSafeRef);
            updateSample.Materials = new RendererUpdate.Types.Materials();
            updateSample.Materials.Ids.AddRange(materialsAssetSafeRefs.Select(GetAssetIdentifierPayload));
        }
    }
}