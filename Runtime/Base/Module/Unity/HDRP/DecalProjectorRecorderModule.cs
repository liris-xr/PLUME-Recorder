#if HDRP_ENABLED
using Google.Protobuf.WellKnownTypes;
using PLUME.Base.Module.Unity.Common;
using PLUME.Core.Recorder;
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

        protected override void WriteChanges(bool full, ref State r, in State c, UpdateSampleBuilder sample,
            RecorderContext ctx)
        {
            if (StateDiff.Take(full, ref r.Enabled, c.Enabled))
                sample.Get().Enabled = c.Enabled;
            if (StateDiff.Take(full, ref r.Material, c.Material))
                sample.Get().Material = ctx.GetAssetIdentifierPayload(c.Material);
            if (StateDiff.Take(full, ref r.Size, c.Size))
                sample.Get().Size = c.Size.ToPayload();
            if (StateDiff.Take(full, ref r.Pivot, c.Pivot))
                sample.Get().Pivot = c.Pivot.ToPayload();
            if (StateDiff.Take(full, ref r.UvScale, c.UvScale))
                sample.Get().UvScale = c.UvScale.ToPayload();
            if (StateDiff.Take(full, ref r.UvBias, c.UvBias))
                sample.Get().UvBias = c.UvBias.ToPayload();
            if (StateDiff.Take(full, ref r.FadeFactor, c.FadeFactor))
                sample.Get().FadeFactor = c.FadeFactor;
            if (StateDiff.Take(full, ref r.DrawDistance, c.DrawDistance))
                sample.Get().DrawDistance = c.DrawDistance;
            if (StateDiff.Take(full, ref r.FadeScale, c.FadeScale))
                sample.Get().FadeScale = c.FadeScale;
            if (StateDiff.Take(full, ref r.StartAngleFade, c.StartAngleFade))
                sample.Get().StartAngleFade = c.StartAngleFade;
            if (StateDiff.Take(full, ref r.EndAngleFade, c.EndAngleFade))
                sample.Get().EndAngleFade = c.EndAngleFade;
            if (StateDiff.Take(full, ref r.DecalLayerMask, c.DecalLayerMask))
                sample.Get().DecalLayerMask = c.DecalLayerMask;
            if (StateDiff.Take(full, ref r.ScaleMode, c.ScaleMode))
                sample.Get().ScaleMode = c.ScaleMode.ToPayload();
            if (StateDiff.Take(full, ref r.AffectsTransparency, c.AffectsTransparency))
                sample.Get().AffectsTransparency = c.AffectsTransparency;
        }
    }
}
#endif
