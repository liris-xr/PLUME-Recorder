using Google.Protobuf.WellKnownTypes;
using PLUME.Base.Module.Unity.Common;
using PLUME.Core.Recorder;
using PLUME.Sample.Unity;
using UnityEngine;
using UnityEngine.Scripting;
using static PLUME.Core.Utils.SampleUtils;

namespace PLUME.Base.Module.Unity.Renderer.SpriteRenderer
{
    [Preserve]
    public class SpriteRendererRecorderModule : ComponentLifecycleRecorderModule<UnityEngine.SpriteRenderer,
        SpriteRendererCreate, SpriteRendererDestroy>
    {
        protected override SpriteRendererCreate CreateCreateSample(ComponentIdentifier id,
            UnityEngine.SpriteRenderer component) => new() { Component = id };

        protected override SpriteRendererDestroy CreateDestroySample(ComponentIdentifier id) =>
            new() { Component = id };
    }

    /// <summary>
    /// Records the sprite renderer properties, polled as Animators swap sprites and colors outside hooked calls.
    /// </summary>
    [Preserve]
    public class SpriteRendererPropertiesRecorderModule : PolledComponentRecorderModule<UnityEngine.SpriteRenderer,
        SpriteRendererPropertiesRecorderModule.State, Empty, Empty, SpriteRendererUpdate, Empty>
    {
        public struct State
        {
            public Sprite Sprite;
            public Color Color;
            public bool FlipX;
            public bool FlipY;
            public UnityEngine.SpriteDrawMode DrawMode;
            public Vector2 Size;
            public UnityEngine.SpriteTileMode TileMode;
            public float AdaptiveModeThreshold;
            public SpriteMaskInteraction MaskInteraction;
            public UnityEngine.SpriteSortPoint SpriteSortPoint;
        }

        protected override bool PollOnlyChanged => true;

        protected override bool RecordLifecycle => false;

        protected override Empty CreateCreateSample(ComponentIdentifier id) => new();

        protected override Empty CreateDestroySample(ComponentIdentifier id) => new();

        protected override SpriteRendererUpdate CreateUpdateSample(ComponentIdentifier id) => new() { Component = id };

        protected override State ReadState(UnityEngine.SpriteRenderer renderer) => new()
        {
            Sprite = renderer.sprite,
            Color = renderer.color,
            FlipX = renderer.flipX,
            FlipY = renderer.flipY,
            DrawMode = renderer.drawMode,
            Size = renderer.size,
            TileMode = renderer.tileMode,
            AdaptiveModeThreshold = renderer.adaptiveModeThreshold,
            MaskInteraction = renderer.maskInteraction,
            SpriteSortPoint = renderer.spriteSortPoint
        };

        protected override void WriteChanges(bool full, ref State r, in State c, UpdateSampleBuilder sample,
            RecorderContext ctx)
        {
            if (StateDiff.Take(full, ref r.Sprite, c.Sprite))
                sample.Get().Sprite = ctx.GetAssetIdentifierPayload(c.Sprite);
            if (StateDiff.Take(full, ref r.Color, c.Color))
                sample.Get().Color = c.Color.ToPayload();
            if (StateDiff.Take(full, ref r.FlipX, c.FlipX))
                sample.Get().FlipX = c.FlipX;
            if (StateDiff.Take(full, ref r.FlipY, c.FlipY))
                sample.Get().FlipY = c.FlipY;
            if (StateDiff.Take(full, ref r.DrawMode, c.DrawMode))
                sample.Get().DrawMode = c.DrawMode.ToPayload();
            if (StateDiff.Take(full, ref r.Size, c.Size))
                sample.Get().Size = c.Size.ToPayload();
            if (StateDiff.Take(full, ref r.TileMode, c.TileMode))
                sample.Get().TileMode = c.TileMode.ToPayload();
            if (StateDiff.Take(full, ref r.AdaptiveModeThreshold, c.AdaptiveModeThreshold))
                sample.Get().AdaptiveModeThreshold = c.AdaptiveModeThreshold;
            if (StateDiff.Take(full, ref r.MaskInteraction, c.MaskInteraction))
                sample.Get().MaskInteraction = c.MaskInteraction.ToPayload();
            if (StateDiff.Take(full, ref r.SpriteSortPoint, c.SpriteSortPoint))
                sample.Get().SpriteSortPoint = c.SpriteSortPoint.ToPayload();
        }
    }
}
