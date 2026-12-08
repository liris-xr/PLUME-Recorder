using Google.Protobuf.WellKnownTypes;
using PLUME.Base.Module.Unity.Common;
using PLUME.Core.Recorder;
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
        protected override TrailRendererCreate CreateCreateSample(ComponentIdentifier id,
            UnityEngine.TrailRenderer component) => new() { Component = id };

        protected override TrailRendererDestroy CreateDestroySample(ComponentIdentifier id) => new() { Component = id };
    }

    /// <summary>Records the trail renderer properties.</summary>
    [Preserve]
    public class TrailRendererPropertiesRecorderModule : PolledComponentRecorderModule<UnityEngine.TrailRenderer,
        TrailRendererPropertiesRecorderModule.State, Empty, Empty, TrailRendererUpdate, Empty>
    {
        public struct State
        {
            public UnityEngine.TrailRenderer Component;
            public UnityEngine.Color StartColor;
            public UnityEngine.Color EndColor;
            public float StartWidth;
            public float EndWidth;

            // Last recorded, compared by value: their getters allocate copies.
            public Gradient Color;
            public AnimationCurve WidthCurve;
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
            Component = trail,
            StartColor = trail.startColor,
            EndColor = trail.endColor,
            StartWidth = trail.startWidth,
            EndWidth = trail.endWidth,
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

        protected override void WriteChanges(bool full, ref State r, in State c, UpdateSampleBuilder sample,
            RecorderContext ctx)
        {
            // The gradient and the width curve are read when set (notified), animated, or when their ends changed:
            // their getters allocate.
            var endsChanged = StateDiff.Take(full, ref r.StartColor, c.StartColor) |
                              StateDiff.Take(full, ref r.EndColor, c.EndColor) |
                              StateDiff.Take(full, ref r.StartWidth, c.StartWidth) |
                              StateDiff.Take(full, ref r.EndWidth, c.EndWidth);

            if (full || endsChanged || IsNotified || IsAnimated)
            {
                var color = c.Component.colorGradient;
                if (full || !color.Equals(r.Color))
                {
                    r.Color = color;
                    sample.Get().Color = color.ToPayload();
                }

                var widthCurve = c.Component.widthCurve;
                if (full || !widthCurve.Equals(r.WidthCurve))
                {
                    r.WidthCurve = widthCurve;
                    sample.Get().WidthCurve = widthCurve.ToPayload();
                }
            }

            if (StateDiff.Take(full, ref r.Emitting, c.Emitting))
                sample.Get().Emitting = c.Emitting;
            if (StateDiff.Take(full, ref r.Time, c.Time))
                sample.Get().Time = c.Time;
            if (StateDiff.Take(full, ref r.MinVertexDistance, c.MinVertexDistance))
                sample.Get().MinVertexDistance = c.MinVertexDistance;
            if (StateDiff.Take(full, ref r.WidthMultiplier, c.WidthMultiplier))
                sample.Get().WidthMultiplier = c.WidthMultiplier;
            if (StateDiff.Take(full, ref r.CornerVertices, c.CornerVertices))
                sample.Get().CornerVertices = c.CornerVertices;
            if (StateDiff.Take(full, ref r.EndCapVertices, c.EndCapVertices))
                sample.Get().EndCapVertices = c.EndCapVertices;
            if (StateDiff.Take(full, ref r.Alignment, c.Alignment))
                sample.Get().Alignment = c.Alignment.ToPayload();
            if (StateDiff.Take(full, ref r.TextureMode, c.TextureMode))
                sample.Get().TextureMode = c.TextureMode.ToPayload();
            if (StateDiff.Take(full, ref r.TextureScale, c.TextureScale))
                sample.Get().TextureScale = c.TextureScale.ToPayload();
            if (StateDiff.Take(full, ref r.ShadowBias, c.ShadowBias))
                sample.Get().ShadowBias = c.ShadowBias;
            if (StateDiff.Take(full, ref r.GenerateLightingData, c.GenerateLightingData))
                sample.Get().GenerateLightingData = c.GenerateLightingData;
            if (StateDiff.Take(full, ref r.MaskInteraction, c.MaskInteraction))
                sample.Get().MaskInteraction = c.MaskInteraction.ToPayload();
        }
    }
}
