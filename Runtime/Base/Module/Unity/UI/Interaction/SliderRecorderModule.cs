using PLUME.Base.Module.Unity.Common;
using PLUME.Core.Recorder;
using PLUME.Sample.Unity;
using PLUME.Sample.Unity.UI;
using UnityEngine.Scripting;
using Empty = Google.Protobuf.WellKnownTypes.Empty;

namespace PLUME.Base.Module.Unity.UI.Interaction
{
    [Preserve]
    public class SliderRecorderModule : PolledComponentRecorderModule<UnityEngine.UI.Slider,
        SliderRecorderModule.State, SliderCreate, SliderDestroy, SliderUpdate, Empty>
    {
        public struct State
        {
            public float Value;
            public float MinValue;
            public float MaxValue;
            public bool WholeNumbers;
            public int Direction;
        }

        protected override SliderCreate CreateCreateSample(ComponentIdentifier id) => new() { Component = id };

        protected override SliderDestroy CreateDestroySample(ComponentIdentifier id) => new() { Component = id };

        protected override SliderUpdate CreateUpdateSample(ComponentIdentifier id) => new() { Component = id };

        protected override State ReadState(UnityEngine.UI.Slider slider) => new()
        {
            Value = slider.value,
            MinValue = slider.minValue,
            MaxValue = slider.maxValue,
            WholeNumbers = slider.wholeNumbers,
            Direction = (int)slider.direction
        };

        protected override void WriteChanges(bool full, ref State r, in State c, UpdateSampleBuilder sample,
            RecorderContext ctx)
        {
            if (StateDiff.Take(full, ref r.Value, c.Value))
                sample.Get().Value = c.Value;
            if (StateDiff.Take(full, ref r.MinValue, c.MinValue))
                sample.Get().MinValue = c.MinValue;
            if (StateDiff.Take(full, ref r.MaxValue, c.MaxValue))
                sample.Get().MaxValue = c.MaxValue;
            if (StateDiff.Take(full, ref r.WholeNumbers, c.WholeNumbers))
                sample.Get().WholeNumbers = c.WholeNumbers;
            if (StateDiff.Take(full, ref r.Direction, c.Direction))
                sample.Get().Direction = (SliderDirection)c.Direction;
        }
    }
}
