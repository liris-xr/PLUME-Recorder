using PLUME.Base.Hooks;
using PLUME.Base.Module.Unity.Common;
using PLUME.Core.Recorder;
using PLUME.Sample.Unity;
using UnityEngine;
using UnityEngine.Scripting;
using static PLUME.Core.Utils.SampleUtils;

namespace PLUME.Base.Module.Unity.Renderer.LineRenderer
{
    /// <summary>
    /// Records the line renderer properties, positions excepted (see <see cref="LineRendererPositionsRecorderModule"/>).
    /// </summary>
    [Preserve]
    public class LineRendererRecorderModule : PolledComponentRecorderModule<UnityEngine.LineRenderer,
        LineRendererRecorderModule.State, LineRendererCreate, LineRendererDestroy, LineRendererUpdate,
        Google.Protobuf.WellKnownTypes.Empty>
    {
        public struct State
        {
            public UnityEngine.LineRenderer Component;
            public UnityEngine.Color StartColor;
            public UnityEngine.Color EndColor;
            public float StartWidth;
            public float EndWidth;

            // Last recorded, compared by value: their getters allocate copies.
            public Gradient Color;
            public AnimationCurve WidthCurve;
            public float WidthMultiplier;
            public bool Loop;
            public bool UseWorldSpace;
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

        protected override void OnCreate(RecorderContext ctx)
        {
            base.OnCreate(ctx);

            // These setters are redirected to hooks, so their calls are not notified as changes.
            Subscribe<UnityEngine.LineRenderer, Gradient>(
                h => LineRendererHooks.OnColorChanged += h.Invoke, h => LineRendererHooks.OnColorChanged -= h.Invoke,
                (line, _) => ChangeHooks.NotifyChanged(line));
            Subscribe<UnityEngine.LineRenderer, AnimationCurve>(
                h => LineRendererHooks.OnWidthCurveChanged += h.Invoke,
                h => LineRendererHooks.OnWidthCurveChanged -= h.Invoke,
                (line, _) => ChangeHooks.NotifyChanged(line));
            Subscribe<UnityEngine.LineRenderer, float>(
                h => LineRendererHooks.OnWidthMultiplierChanged += h.Invoke,
                h => LineRendererHooks.OnWidthMultiplierChanged -= h.Invoke,
                (line, _) => ChangeHooks.NotifyChanged(line));
        }

        protected override LineRendererCreate CreateCreateSample(ComponentIdentifier id) => new() { Component = id };

        protected override LineRendererDestroy CreateDestroySample(ComponentIdentifier id) => new() { Component = id };

        protected override LineRendererUpdate CreateUpdateSample(ComponentIdentifier id) => new() { Component = id };

        protected override State ReadState(UnityEngine.LineRenderer line) => new()
        {
            Component = line,
            StartColor = line.startColor,
            EndColor = line.endColor,
            StartWidth = line.startWidth,
            EndWidth = line.endWidth,
            WidthMultiplier = line.widthMultiplier,
            Loop = line.loop,
            UseWorldSpace = line.useWorldSpace,
            CornerVertices = line.numCornerVertices,
            EndCapVertices = line.numCapVertices,
            Alignment = line.alignment,
            TextureMode = line.textureMode,
            TextureScale = line.textureScale,
            ShadowBias = line.shadowBias,
            GenerateLightingData = line.generateLightingData,
            MaskInteraction = line.maskInteraction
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

            if (StateDiff.Take(full, ref r.WidthMultiplier, c.WidthMultiplier))
                sample.Get().WidthMultiplier = c.WidthMultiplier;
            if (StateDiff.Take(full, ref r.Loop, c.Loop))
                sample.Get().Loop = c.Loop;
            if (StateDiff.Take(full, ref r.UseWorldSpace, c.UseWorldSpace))
                sample.Get().UseWorldSpace = c.UseWorldSpace;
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
