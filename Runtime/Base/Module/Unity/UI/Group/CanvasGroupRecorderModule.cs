using Google.Protobuf.WellKnownTypes;
using PLUME.Base.Module.Unity.Common;
using PLUME.Core.Recorder;
using PLUME.Sample.Unity;
using PLUME.Sample.Unity.UI;
using UnityEngine.Scripting;

namespace PLUME.Base.Module.Unity.UI.Group
{
    [Preserve]
    public class CanvasGroupRecorderModule : PolledComponentRecorderModule<UnityEngine.CanvasGroup,
        CanvasGroupRecorderModule.State, CanvasGroupCreate, CanvasGroupDestroy, CanvasGroupUpdate, Empty>
    {
        public struct State
        {
            public bool Enabled;
            public float Alpha;
            public bool Interactable;
            public bool BlocksRaycasts;
            public bool IgnoreParentGroups;
        }

        protected override CanvasGroupCreate CreateCreateSample(ComponentIdentifier id) => new() { Component = id };

        protected override CanvasGroupDestroy CreateDestroySample(ComponentIdentifier id) => new() { Component = id };

        protected override CanvasGroupUpdate CreateUpdateSample(ComponentIdentifier id) => new() { Component = id };

        protected override State ReadState(UnityEngine.CanvasGroup group) => new()
        {
            Enabled = group.enabled,
            Alpha = group.alpha,
            Interactable = group.interactable,
            BlocksRaycasts = group.blocksRaycasts,
            IgnoreParentGroups = group.ignoreParentGroups
        };

        protected override void WriteChanges(bool full, ref State r, in State c, UpdateSampleBuilder sample,
            RecorderContext ctx)
        {
            if (StateDiff.Take(full, ref r.Enabled, c.Enabled))
                sample.Get().Enabled = c.Enabled;
            if (StateDiff.Take(full, ref r.Alpha, c.Alpha))
                sample.Get().Alpha = c.Alpha;
            if (StateDiff.Take(full, ref r.Interactable, c.Interactable))
                sample.Get().Interactable = c.Interactable;
            if (StateDiff.Take(full, ref r.BlocksRaycasts, c.BlocksRaycasts))
                sample.Get().BlocksRaycasts = c.BlocksRaycasts;
            if (StateDiff.Take(full, ref r.IgnoreParentGroups, c.IgnoreParentGroups))
                sample.Get().IgnoreParentGroups = c.IgnoreParentGroups;
        }
    }
}
