#if HDRP_ENABLED
using Google.Protobuf.WellKnownTypes;
using PLUME.Base.Module.Unity.Common;
using PLUME.Sample.Unity;
using PLUME.Sample.Unity.HDRP;
using UnityEngine;
using UnityEngine.Scripting;
using static PLUME.Core.Utils.SampleUtils;
using DecalProjector = UnityEngine.Rendering.HighDefinition.DecalProjector;

namespace PLUME.Base.Module.Unity.HDRP
{
    [Preserve]
    public class DecalProjectorRecorderModule : PolledComponentRecorderModule<DecalProjector,
        DecalProjectorRecorderModule.State, DecalProjectorCreate, DecalProjectorDestroy, DecalProjectorUpdate, Empty>
    {
        public struct State
        {
            public bool Enabled;
            public Material Material;
            public Vector3 Size;
            public Vector3 Pivot;
            public Vector2 UvScale;
            public Vector2 UvBias;
            public float FadeFactor;
            public float DrawDistance;
            public float FadeScale;
            public float StartAngleFade;
            public float EndAngleFade;
            public uint DecalLayerMask;
            public UnityEngine.Rendering.HighDefinition.DecalScaleMode ScaleMode;
            public bool AffectsTransparency;
        }

        protected override bool PollOnlyChanged => true;

        protected override DecalProjectorCreate CreateCreateSample(ComponentIdentifier id) => new() { Component = id };

        protected override DecalProjectorDestroy CreateDestroySample(ComponentIdentifier id) => new() { Component = id };

        protected override DecalProjectorUpdate CreateUpdateSample(ComponentIdentifier id) => new() { Component = id };

        protected override State ReadState(DecalProjector projector) => new()
        {
            Enabled = projector.enabled,
            Material = projector.material,
            Size = projector.size,
            Pivot = projector.pivot,
            UvScale = projector.uvScale,
            UvBias = projector.uvBias,
            FadeFactor = projector.fadeFactor,
            DrawDistance = projector.drawDistance,
            FadeScale = projector.fadeScale,
            StartAngleFade = projector.startAngleFade,
            EndAngleFade = projector.endAngleFade,
            DecalLayerMask = (uint)projector.decalLayerMask,
            ScaleMode = projector.scaleMode,
            AffectsTransparency = projector.affectsTransparency
        };

        protected override void WriteChanges(bool has, in State p, in State c, UpdateSampleBuilder sample)
        {
            if (StateDiff.Changed(has, p.Enabled, c.Enabled))
                sample.Get().Enabled = c.Enabled;
            if (StateDiff.Changed(has, p.Material, c.Material))
                sample.Get().Material = GetAssetIdentifierPayload(c.Material);
            if (StateDiff.Changed(has, p.Size, c.Size))
                sample.Get().Size = c.Size.ToPayload();
            if (StateDiff.Changed(has, p.Pivot, c.Pivot))
                sample.Get().Pivot = c.Pivot.ToPayload();
            if (StateDiff.Changed(has, p.UvScale, c.UvScale))
                sample.Get().UvScale = c.UvScale.ToPayload();
            if (StateDiff.Changed(has, p.UvBias, c.UvBias))
                sample.Get().UvBias = c.UvBias.ToPayload();
            if (StateDiff.Changed(has, p.FadeFactor, c.FadeFactor))
                sample.Get().FadeFactor = c.FadeFactor;
            if (StateDiff.Changed(has, p.DrawDistance, c.DrawDistance))
                sample.Get().DrawDistance = c.DrawDistance;
            if (StateDiff.Changed(has, p.FadeScale, c.FadeScale))
                sample.Get().FadeScale = c.FadeScale;
            if (StateDiff.Changed(has, p.StartAngleFade, c.StartAngleFade))
                sample.Get().StartAngleFade = c.StartAngleFade;
            if (StateDiff.Changed(has, p.EndAngleFade, c.EndAngleFade))
                sample.Get().EndAngleFade = c.EndAngleFade;
            if (!has || p.DecalLayerMask != c.DecalLayerMask)
                sample.Get().DecalLayerMask = c.DecalLayerMask;
            if (StateDiff.Changed(has, (int)p.ScaleMode, (int)c.ScaleMode))
                sample.Get().ScaleMode = c.ScaleMode.ToPayload();
            if (StateDiff.Changed(has, p.AffectsTransparency, c.AffectsTransparency))
                sample.Get().AffectsTransparency = c.AffectsTransparency;
        }
    }
}
#endif
