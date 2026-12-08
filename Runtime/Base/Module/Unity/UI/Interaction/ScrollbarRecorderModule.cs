using PLUME.Base.Module.Unity.Common;
using PLUME.Core.Recorder;
using PLUME.Sample.Unity;
using PLUME.Sample.Unity.UI;
using UnityEngine.Scripting;
using Empty = Google.Protobuf.WellKnownTypes.Empty;

namespace PLUME.Base.Module.Unity.UI.Interaction
{
    [Preserve]
    public class ScrollbarRecorderModule : PolledComponentRecorderModule<UnityEngine.UI.Scrollbar,
        ScrollbarRecorderModule.State, ScrollbarCreate, ScrollbarDestroy, ScrollbarUpdate, Empty>
    {
        public struct State
        {
            public float Value;
            public float Size;
            public int NumberOfSteps;
            public int Direction;
        }

        protected override ScrollbarCreate CreateCreateSample(ComponentIdentifier id) => new() { Component = id };

        protected override ScrollbarDestroy CreateDestroySample(ComponentIdentifier id) => new() { Component = id };

        protected override ScrollbarUpdate CreateUpdateSample(ComponentIdentifier id) => new() { Component = id };

        protected override State ReadState(UnityEngine.UI.Scrollbar scrollbar) => new()
        {
            Value = scrollbar.value,
            Size = scrollbar.size,
            NumberOfSteps = scrollbar.numberOfSteps,
            Direction = (int)scrollbar.direction
        };

        protected override void WriteChanges(bool full, ref State r, in State c, UpdateSampleBuilder sample,
            RecorderContext ctx)
        {
            if (StateDiff.Take(full, ref r.Value, c.Value))
                sample.Get().Value = c.Value;
            if (StateDiff.Take(full, ref r.Size, c.Size))
                sample.Get().Size = c.Size;
            if (StateDiff.Take(full, ref r.NumberOfSteps, c.NumberOfSteps))
                sample.Get().NumberOfSteps = c.NumberOfSteps;
            if (StateDiff.Take(full, ref r.Direction, c.Direction))
                sample.Get().Direction = (ScrollbarDirection)c.Direction;
        }
    }
}
