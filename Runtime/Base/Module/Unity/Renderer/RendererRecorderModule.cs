using System.Collections.Generic;
using Google.Protobuf.WellKnownTypes;
using PLUME.Base.Hooks;
using PLUME.Base.Module.Unity.Common;
using PLUME.Base.Module.Unity.MeshFilter;
using PLUME.Core.Recorder;
using PLUME.Sample.Unity;
using UnityEngine;
using UnityEngine.Scripting;
using static PLUME.Core.Utils.SampleUtils;

namespace PLUME.Base.Module.Unity.Renderer
{
    /// <summary>
    /// Records the properties shared by every renderer, whatever its type, including renderers that no module creates
    /// (e.g. the ones of visual effects and particle systems, or internal types), which the viewer adopts. Creation
    /// and type-specific properties are recorded by the modules of each renderer type.
    /// </summary>
    [Preserve]
    public class RendererRecorderModule : PolledComponentRecorderModule<UnityEngine.Renderer,
        RendererRecorderModule.State, Empty, Empty, RendererUpdate, Empty>
    {
        public struct State
        {
            public bool Enabled;
            public UnityEngine.Rendering.ShadowCastingMode ShadowCastingMode;
            public bool ReceiveShadows;
            public uint RenderingLayerMask;
            public UnityEngine.Rendering.LightProbeUsage LightProbeUsage;
            public UnityEngine.Rendering.ReflectionProbeUsage ReflectionProbeUsage;
            public UnityEngine.Transform ProbeAnchor;
            public int SortingLayerId;
            public int SortingOrder;
            public int LightmapIndex;
            public Vector4 LightmapScaleOffset;
            public int RealtimeLightmapIndex;
            public Vector4 RealtimeLightmapScaleOffset;
            public int MaterialsHash;
            public UnityEngine.Bounds LocalBounds;
        }

        // The shared materials of the renderer being polled: filled by ReadState, written by WriteChanges.
        private readonly List<Material> _materials = new();

        protected override bool PollOnlyChanged => true;

        protected override bool RecordLifecycle => false;

        protected override Empty CreateCreateSample(ComponentIdentifier id) => new();

        protected override Empty CreateDestroySample(ComponentIdentifier id) => new();

        protected override RendererUpdate CreateUpdateSample(ComponentIdentifier id) => new() { Component = id };

        protected override void OnCreate(RecorderContext ctx)
        {
            base.OnCreate(ctx);

            // These setters are redirected to hooks, so their calls are not notified as changes.
            Subscribe<UnityEngine.Renderer, bool>(
                h => RendererHooks.OnEnabledChanged += h.Invoke, h => RendererHooks.OnEnabledChanged -= h.Invoke,
                (renderer, _) => ChangeHooks.NotifyChanged(renderer));
            Subscribe<UnityEngine.Renderer, IEnumerable<Material>>(
                h => RendererHooks.OnMaterialsChanged += h.Invoke, h => RendererHooks.OnMaterialsChanged -= h.Invoke,
                (renderer, _) => ChangeHooks.NotifyChanged(renderer));
            Subscribe<UnityEngine.Renderer, IEnumerable<Material>>(
                h => RendererHooks.OnSharedMaterialsChanged += h.Invoke,
                h => RendererHooks.OnSharedMaterialsChanged -= h.Invoke,
                (renderer, _) => ChangeHooks.NotifyChanged(renderer));

            // A new mesh changes the bounds.
            Subscribe<UnityEngine.MeshFilter, Mesh>(
                h => MeshFilterHooks.OnMeshChanged += h.Invoke, h => MeshFilterHooks.OnMeshChanged -= h.Invoke,
                (meshFilter, _) => NotifyRendererChanged(meshFilter));
            Subscribe<UnityEngine.MeshFilter, Mesh>(
                h => MeshFilterHooks.OnSharedMeshChanged += h.Invoke,
                h => MeshFilterHooks.OnSharedMeshChanged -= h.Invoke,
                (meshFilter, _) => NotifyRendererChanged(meshFilter));
            Subscribe<SkinnedMeshRenderer, Mesh>(
                h => SkinnedMeshRendererHooks.OnSharedMeshChanged += h.Invoke,
                h => SkinnedMeshRendererHooks.OnSharedMeshChanged -= h.Invoke,
                (renderer, _) => ChangeHooks.NotifyChanged(renderer));
        }

        private static void NotifyRendererChanged(Component component)
        {
            if (component.TryGetComponent<UnityEngine.Renderer>(out var renderer))
                ChangeHooks.NotifyChanged(renderer);
        }

        protected override State ReadState(UnityEngine.Renderer renderer)
        {
            renderer.GetSharedMaterials(_materials);
            var materialsHash = _materials.Count;
            foreach (var material in _materials)
                materialsHash = materialsHash * 31 + (material is null ? 0 : material.GetInstanceID());

            return new State
            {
                Enabled = renderer.enabled,
                ShadowCastingMode = renderer.shadowCastingMode,
                ReceiveShadows = renderer.receiveShadows,
                RenderingLayerMask = renderer.renderingLayerMask,
                LightProbeUsage = renderer.lightProbeUsage,
                ReflectionProbeUsage = renderer.reflectionProbeUsage,
                ProbeAnchor = renderer.probeAnchor,
                SortingLayerId = renderer.sortingLayerID,
                SortingOrder = renderer.sortingOrder,
                LightmapIndex = renderer.lightmapIndex,
                LightmapScaleOffset = renderer.lightmapScaleOffset,
                RealtimeLightmapIndex = renderer.realtimeLightmapIndex,
                RealtimeLightmapScaleOffset = renderer.realtimeLightmapScaleOffset,
                MaterialsHash = materialsHash,
                LocalBounds = GetLocalBounds(renderer)
            };
        }

        protected override void WriteChanges(bool full, ref State r, in State c, UpdateSampleBuilder sample,
            RecorderContext ctx)
        {
            if (StateDiff.Take(full, ref r.LocalBounds, c.LocalBounds))
                sample.Get().LocalBounds = c.LocalBounds.ToPayload();
            if (StateDiff.Take(full, ref r.Enabled, c.Enabled))
                sample.Get().Enabled = c.Enabled;
            if (StateDiff.Take(full, ref r.ShadowCastingMode, c.ShadowCastingMode))
                sample.Get().ShadowCastingMode = c.ShadowCastingMode.ToPayload();
            if (StateDiff.Take(full, ref r.ReceiveShadows, c.ReceiveShadows))
                sample.Get().ReceiveShadows = c.ReceiveShadows;
            if (StateDiff.Take(full, ref r.RenderingLayerMask, c.RenderingLayerMask))
                sample.Get().RenderingLayerMask = c.RenderingLayerMask;
            if (StateDiff.Take(full, ref r.LightProbeUsage, c.LightProbeUsage))
                sample.Get().LightProbeUsage = c.LightProbeUsage.ToPayload();
            if (StateDiff.Take(full, ref r.ReflectionProbeUsage, c.ReflectionProbeUsage))
                sample.Get().ReflectionProbeUsage = c.ReflectionProbeUsage.ToPayload();
            if (StateDiff.Take(full, ref r.ProbeAnchor, c.ProbeAnchor))
                sample.Get().ProbeAnchor = ctx.GetComponentIdentifierPayload(c.ProbeAnchor);
            if (StateDiff.Take(full, ref r.SortingLayerId, c.SortingLayerId))
                sample.Get().SortingLayerId = c.SortingLayerId;
            if (StateDiff.Take(full, ref r.SortingOrder, c.SortingOrder))
                sample.Get().SortingOrder = c.SortingOrder;
            if (StateDiff.Take(full, ref r.LightmapIndex, c.LightmapIndex))
                sample.Get().LightmapIndex = c.LightmapIndex;
            if (StateDiff.Take(full, ref r.LightmapScaleOffset, c.LightmapScaleOffset))
                sample.Get().LightmapScaleOffset = c.LightmapScaleOffset.ToPayload();
            if (StateDiff.Take(full, ref r.RealtimeLightmapIndex, c.RealtimeLightmapIndex))
                sample.Get().RealtimeLightmapIndex = c.RealtimeLightmapIndex;
            if (StateDiff.Take(full, ref r.RealtimeLightmapScaleOffset, c.RealtimeLightmapScaleOffset))
                sample.Get().RealtimeLightmapScaleOffset = c.RealtimeLightmapScaleOffset.ToPayload();

            if (StateDiff.Take(full, ref r.MaterialsHash, c.MaterialsHash) && !HasEngineMaterial(_materials))
            {
                var materials = new RendererUpdate.Types.Materials();
                foreach (var material in _materials)
                    materials.Ids.Add(ctx.GetAssetIdentifierPayload(material));
                sample.Get().Materials = materials;
            }
        }

        // Static batching moves the bounds of the combined renderers to world space.
        private static UnityEngine.Bounds GetLocalBounds(UnityEngine.Renderer renderer) =>
            renderer.isPartOfStaticBatch && renderer.TryGetComponent<UnityEngine.MeshFilter>(out var meshFilter) &&
            StaticBatchedMeshes.TryGetOriginalMesh(meshFilter, out var mesh)
                ? mesh.bounds
                : renderer.localBounds;

        // Materials generated and kept up to date by the engine (e.g. by visual effects) cannot be replayed, and
        // assigning them would override the ones the viewer's engine generates.
        private static bool HasEngineMaterial(List<Material> materials)
        {
            foreach (var material in materials)
            {
                if (material != null && (material.hideFlags & HideFlags.DontSave) != 0)
                    return true;
            }

            return false;
        }
    }
}
