using Google.Protobuf.WellKnownTypes;
using PLUME.Base.Module.Unity.Common;
using PLUME.Core.Recorder;
using PLUME.Sample.Unity;
using PLUME.Sample.Unity.UI;
using UnityEngine;
using UnityEngine.Scripting;
using static PLUME.Core.Utils.SampleUtils;

namespace PLUME.Base.Module.Unity.UI.Graphics.Image
{
    [Preserve]
    public class ImageRecorderModule : PolledComponentRecorderModule<UnityEngine.UI.Image,
        ImageRecorderModule.State, ImageCreate, ImageDestroy, ImageUpdate, Empty>
    {
        public struct State
        {
            public Sprite Sprite;
            public UnityEngine.UI.Image.Type Type;
            public bool PreserveAspect;
            public bool FillCenter;
            public UnityEngine.UI.Image.FillMethod FillMethod;
            public float FillAmount;
            public bool FillClockwise;
            public int FillOrigin;
            public bool UseSpriteMesh;
            public float PixelsPerUnitMultiplier;
        }

        protected override ImageCreate CreateCreateSample(ComponentIdentifier id) => new() { Component = id };

        protected override ImageDestroy CreateDestroySample(ComponentIdentifier id) => new() { Component = id };

        protected override ImageUpdate CreateUpdateSample(ComponentIdentifier id) => new() { Component = id };

        protected override State ReadState(UnityEngine.UI.Image image) => new()
        {
            Sprite = image.sprite,
            Type = image.type,
            PreserveAspect = image.preserveAspect,
            FillCenter = image.fillCenter,
            FillMethod = image.fillMethod,
            FillAmount = image.fillAmount,
            FillClockwise = image.fillClockwise,
            FillOrigin = image.fillOrigin,
            UseSpriteMesh = image.useSpriteMesh,
            PixelsPerUnitMultiplier = image.pixelsPerUnitMultiplier
        };

        protected override void WriteChanges(bool full, ref State r, in State c, UpdateSampleBuilder sample,
            RecorderContext ctx)
        {
            if (StateDiff.Take(full, ref r.Sprite, c.Sprite))
                sample.Get().Sprite = ctx.GetAssetIdentifierPayload(c.Sprite);
            if (StateDiff.Take(full, ref r.Type, c.Type))
                sample.Get().Type = c.Type.ToPayload();
            if (StateDiff.Take(full, ref r.PreserveAspect, c.PreserveAspect))
                sample.Get().PreserveAspect = c.PreserveAspect;
            if (StateDiff.Take(full, ref r.FillCenter, c.FillCenter))
                sample.Get().FillCenter = c.FillCenter;
            if (StateDiff.Take(full, ref r.FillMethod, c.FillMethod))
                sample.Get().FillMethod = (ImageFillMethod)(int)c.FillMethod;
            if (StateDiff.Take(full, ref r.FillAmount, c.FillAmount))
                sample.Get().FillAmount = c.FillAmount;
            if (StateDiff.Take(full, ref r.FillClockwise, c.FillClockwise))
                sample.Get().FillClockwise = c.FillClockwise;
            if (StateDiff.Take(full, ref r.FillOrigin, c.FillOrigin))
                sample.Get().FillOrigin = c.FillOrigin;
            if (StateDiff.Take(full, ref r.UseSpriteMesh, c.UseSpriteMesh))
                sample.Get().UseSpriteMesh = c.UseSpriteMesh;
            if (StateDiff.Take(full, ref r.PixelsPerUnitMultiplier, c.PixelsPerUnitMultiplier))
                sample.Get().PixelsPerUnitMultiplier = c.PixelsPerUnitMultiplier;
        }
    }

    [Preserve]
    public class ImageGraphicRecorderModule : GraphicRecorderModule<UnityEngine.UI.Image>
    {
    }
}
