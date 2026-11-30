using Google.Protobuf.WellKnownTypes;
using PLUME.Base.Module.Unity.Common;
using PLUME.Sample.Unity;
using UnityEngine;
using UnityEngine.Scripting;
using static PLUME.Core.Utils.SampleUtils;

namespace PLUME.Base.Module.Unity.Renderer.TrailRenderer
{
    [Preserve]
    public class TrailRendererRecorderModule : ComponentLifecycleRecorderModule<UnityEngine.TrailRenderer,
        TrailRendererCreate, TrailRendererDestroy>
    {
        protected override TrailRendererCreate CreateCreateSample(ComponentIdentifier id) => new() { Component = id };

        protected override TrailRendererDestroy CreateDestroySample(ComponentIdentifier id) => new() { Component = id };
    }

    /// <summary>
    /// Records the trail renderer properties. The width curve and color gradient are only read when the trail starts
    /// being recorded, as their getters allocate.
    /// </summary>
    [Preserve]
    public class TrailRendererPropertiesRecorderModule : PolledComponentRecorderModule<UnityEngine.TrailRenderer,
        TrailRendererPropertiesRecorderModule.State, Empty, Empty, TrailRendererUpdate, Empty>
    {
        public struct State
        {
            public UnityEngine.TrailRenderer Trail;
            public bool Emitting;
            public float Time;
            public float MinVertexDistance;
            public float WidthMultiplier;
            public int CornerVertices;
            public int EndCapVertices;
            public LineAlignment Alignment;
            public LineTextureMode TextureMode;
            public Vector2 TextureScale;
            public float ShadowBias;
            public bool GenerateLightingData;
            public SpriteMaskInteraction MaskInteraction;
        }

        protected override bool PollOnlyChanged => true;

        protected override bool RecordLifecycle => false;

        protected override Empty CreateCreateSample(ComponentIdentifier id) => new();

        protected override Empty CreateDestroySample(ComponentIdentifier id) => new();

        protected override TrailRendererUpdate CreateUpdateSample(ComponentIdentifier id) => new() { Component = id };

        protected override State ReadState(UnityEngine.TrailRenderer trail) => new()
        {
            Trail = trail,
            Emitting = trail.emitting,
            Time = trail.time,
            MinVertexDistance = trail.minVertexDistance,
            WidthMultiplier = trail.widthMultiplier,
            CornerVertices = trail.numCornerVertices,
            EndCapVertices = trail.numCapVertices,
            Alignment = trail.alignment,
            TextureMode = trail.textureMode,
            TextureScale = trail.textureScale,
            ShadowBias = trail.shadowBias,
            GenerateLightingData = trail.generateLightingData,
            MaskInteraction = trail.maskInteraction
        };

        protected override void WriteChanges(bool has, in State p, in State c, UpdateSampleBuilder sample)
        {
            if (!has)
            {
                sample.Get().WidthCurve = c.Trail.widthCurve.ToPayload();
                sample.Get().Color = c.Trail.colorGradient.ToPayload();
            }

            if (StateDiff.Changed(has, p.Emitting, c.Emitting))
                sample.Get().Emitting = c.Emitting;
            if (StateDiff.Changed(has, p.Time, c.Time))
                sample.Get().Time = c.Time;
            if (StateDiff.Changed(has, p.MinVertexDistance, c.MinVertexDistance))
                sample.Get().MinVertexDistance = c.MinVertexDistance;
            if (StateDiff.Changed(has, p.WidthMultiplier, c.WidthMultiplier))
                sample.Get().WidthMultiplier = c.WidthMultiplier;
            if (StateDiff.Changed(has, p.CornerVertices, c.CornerVertices))
                sample.Get().CornerVertices = c.CornerVertices;
            if (StateDiff.Changed(has, p.EndCapVertices, c.EndCapVertices))
                sample.Get().EndCapVertices = c.EndCapVertices;
            if (StateDiff.Changed(has, (int)p.Alignment, (int)c.Alignment))
                sample.Get().Alignment = c.Alignment.ToPayload();
            if (StateDiff.Changed(has, (int)p.TextureMode, (int)c.TextureMode))
                sample.Get().TextureMode = c.TextureMode.ToPayload();
            if (StateDiff.Changed(has, p.TextureScale, c.TextureScale))
                sample.Get().TextureScale = c.TextureScale.ToPayload();
            if (StateDiff.Changed(has, p.ShadowBias, c.ShadowBias))
                sample.Get().ShadowBias = c.ShadowBias;
            if (StateDiff.Changed(has, p.GenerateLightingData, c.GenerateLightingData))
                sample.Get().GenerateLightingData = c.GenerateLightingData;
            if (StateDiff.Changed(has, (int)p.MaskInteraction, (int)c.MaskInteraction))
                sample.Get().MaskInteraction = c.MaskInteraction.ToPayload();
        }
    }
}
