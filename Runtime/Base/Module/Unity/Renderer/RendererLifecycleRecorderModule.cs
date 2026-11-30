using PLUME.Base.Module.Unity.Common;
using PLUME.Sample.Unity;
using UnityEngine.Scripting;

namespace PLUME.Base.Module.Unity.Renderer
{
    /// <summary>
    /// Records the creation and destruction of the renderers no other module creates (e.g. the renderers of particle
    /// systems and visual effects), by type.
    /// </summary>
    [Preserve]
    public class RendererLifecycleRecorderModule :
        ComponentLifecycleRecorderModule<UnityEngine.Renderer, RendererCreate, RendererDestroy>
    {
        protected override bool RecordsLifecycle(UnityEngine.Renderer renderer) =>
            renderer is not (UnityEngine.MeshRenderer or UnityEngine.SkinnedMeshRenderer or
                UnityEngine.SpriteRenderer or UnityEngine.LineRenderer or UnityEngine.TrailRenderer);

        protected override RendererCreate CreateCreateSample(ComponentIdentifier id, UnityEngine.Renderer renderer) =>
            new() { Component = id, Type = renderer.GetType().FullName };

        protected override RendererDestroy CreateDestroySample(ComponentIdentifier id) => new() { Component = id };
    }
}
