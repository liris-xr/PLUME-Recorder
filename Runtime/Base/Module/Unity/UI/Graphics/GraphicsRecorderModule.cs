using Google.Protobuf.WellKnownTypes;
using PLUME.Base.Module.Unity.Common;
using PLUME.Core.Recorder;
using PLUME.Sample.Unity;
using PLUME.Sample.Unity.UI;
using UnityEngine;
using UnityEngine.UI;
using static PLUME.Core.Utils.SampleUtils;

namespace PLUME.Base.Module.Unity.UI.Graphics
{
    /// <summary>
    /// Records the <see cref="Graphic"/> properties of a graphic type, whose lifecycle and own properties its typed
    /// module records.
    /// </summary>
    public abstract class GraphicRecorderModule<TG> : PolledComponentRecorderModule<TG,
        GraphicRecorderModule<TG>.State, Empty, Empty, GraphicUpdate, Empty>
        where TG : Graphic
    {
        public struct State
        {
            public bool Enabled;
            public Color Color;
            public Material Material;
            public bool RaycastTarget;
            public Vector4 RaycastPadding;
        }

        protected override bool RecordLifecycle => false;

        protected override Empty CreateCreateSample(ComponentIdentifier id) => new();

        protected override Empty CreateDestroySample(ComponentIdentifier id) => new();

        protected override GraphicUpdate CreateUpdateSample(ComponentIdentifier id) => new() { Component = id };

        /// <summary>Material identifying the graphic's look. Overridden where the <c>material</c> getter would
        /// instantiate a material (e.g. TextMeshPro).</summary>
        protected virtual Material GetRecordedMaterial(TG graphic) => graphic.material;

        protected override State ReadState(TG graphic) => new()
        {
            Enabled = graphic.enabled,
            Color = graphic.color,
            Material = GetRecordedMaterial(graphic),
            RaycastTarget = graphic.raycastTarget,
            RaycastPadding = graphic.raycastPadding
        };

        protected override void WriteChanges(bool full, ref State r, in State c, UpdateSampleBuilder sample,
            RecorderContext ctx)
        {
            if (StateDiff.Take(full, ref r.Enabled, c.Enabled))
                sample.Get().Enabled = c.Enabled;
            if (StateDiff.Take(full, ref r.Color, c.Color))
                sample.Get().Color = c.Color.ToPayload();
            if (StateDiff.Take(full, ref r.Material, c.Material))
                sample.Get().Material = ctx.GetAssetIdentifierPayload(c.Material);
            if (StateDiff.Take(full, ref r.RaycastTarget, c.RaycastTarget))
                sample.Get().RaycastTarget = c.RaycastTarget;
            if (StateDiff.Take(full, ref r.RaycastPadding, c.RaycastPadding))
                sample.Get().RaycastPadding = c.RaycastPadding.ToPayload();
        }
    }
}
