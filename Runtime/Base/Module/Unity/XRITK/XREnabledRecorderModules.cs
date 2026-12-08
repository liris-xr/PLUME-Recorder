#if USE_XRITK_2 || USE_XRITK_3
using Google.Protobuf.WellKnownTypes;
using PLUME.Base.Module.Unity.Common;
using PLUME.Core.Recorder;
using PLUME.Sample.Unity;
using PLUME.Sample.Unity.XRITK;
using UnityEngine;
using UnityEngine.Scripting;
#if USE_XRITK_2
using Interactable = UnityEngine.XR.Interaction.Toolkit.XRBaseInteractable;
using Interactor = UnityEngine.XR.Interaction.Toolkit.XRBaseInteractor;
#elif USE_XRITK_3
using Interactable = UnityEngine.XR.Interaction.Toolkit.Interactables.XRBaseInteractable;
using Interactor = UnityEngine.XR.Interaction.Toolkit.Interactors.XRBaseInteractor;
#endif

namespace PLUME.Base.Module.Unity.XRITK
{
    /// <summary>Records whether an interactable or interactor is enabled, a facet of its own module.</summary>
    public abstract class XREnabledRecorderModule<TC, TUpdate> :
        PolledComponentRecorderModule<TC, bool, Empty, Empty, TUpdate, Empty>
        where TC : Behaviour
        where TUpdate : Google.Protobuf.IMessage
    {
        protected override bool PollOnlyChanged => true;

        protected override bool RecordLifecycle => false;

        protected override Empty CreateCreateSample(ComponentIdentifier id) => new();

        protected override Empty CreateDestroySample(ComponentIdentifier id) => new();

        protected override bool ReadState(TC component) => component.enabled;

        protected override void WriteChanges(bool full, ref bool r, in bool c, UpdateSampleBuilder sample,
            RecorderContext ctx)
        {
            if (StateDiff.Take(full, ref r, c))
                SetEnabled(sample.Get(), c);
        }

        protected abstract void SetEnabled(TUpdate sample, bool enabled);
    }

    [Preserve]
    public class XRBaseInteractableEnabledRecorderModule :
        XREnabledRecorderModule<Interactable, XRBaseInteractableUpdate>
    {
        protected override XRBaseInteractableUpdate CreateUpdateSample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override void SetEnabled(XRBaseInteractableUpdate sample, bool enabled) => sample.Enabled = enabled;
    }

    [Preserve]
    public class XRBaseInteractorEnabledRecorderModule : XREnabledRecorderModule<Interactor, XRBaseInteractorUpdate>
    {
        protected override XRBaseInteractorUpdate CreateUpdateSample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override void SetEnabled(XRBaseInteractorUpdate sample, bool enabled) => sample.Enabled = enabled;
    }
}
#endif
