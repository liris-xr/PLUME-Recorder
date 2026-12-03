#if USE_XRITK_2 || USE_XRITK_3
using PLUME.Base.Module.Unity.Common;
using PLUME.Sample.Unity;
using PLUME.Sample.Unity.XRITK;
using UnityEngine.Scripting;
#if USE_XRITK_2
using Interactor = UnityEngine.XR.Interaction.Toolkit.XRBaseInteractor;
#elif USE_XRITK_3
using Interactor = UnityEngine.XR.Interaction.Toolkit.Interactors.XRBaseInteractor;
#endif

namespace PLUME.Base.Module.Unity.XRITK
{
    [Preserve]
    public class XRBaseInteractorRecorderModule :
        ComponentLifecycleRecorderModule<Interactor, XRBaseInteractorCreate, XRBaseInteractorDestroy>
    {
        protected override XRBaseInteractorCreate CreateCreateSample(ComponentIdentifier id, Interactor component) =>
            new() { Component = id };

        protected override XRBaseInteractorDestroy CreateDestroySample(ComponentIdentifier id) =>
            new() { Component = id };
    }
}
#endif
