using PLUME.Base.Module.Unity.Common;
using PLUME.Sample.Unity;
using UnityEngine.Scripting;

namespace PLUME.Base.Module.Unity.Renderer.MeshRenderer
{
    [Preserve]
    public class MeshRendererRecorderModule : ComponentLifecycleRecorderModule<UnityEngine.MeshRenderer,
        MeshRendererCreate, MeshRendererDestroy>
    {
        protected override MeshRendererCreate CreateCreateSample(ComponentIdentifier id,
            UnityEngine.MeshRenderer component) => new() { Component = id };

        protected override MeshRendererDestroy CreateDestroySample(ComponentIdentifier id) => new() { Component = id };
    }
}
