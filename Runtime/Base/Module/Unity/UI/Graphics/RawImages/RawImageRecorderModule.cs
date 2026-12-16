using Google.Protobuf.WellKnownTypes;
using PLUME.Base.Module.Unity.Common;
using PLUME.Core.Recorder;
using PLUME.Sample.Unity;
using PLUME.Sample.Unity.UI;
using UnityEngine;
using UnityEngine.Scripting;
using static PLUME.Core.Utils.SampleUtils;

namespace PLUME.Base.Module.Unity.UI.Graphics.RawImages
{
    [Preserve]
    public class RawImageRecorderModule : PolledComponentRecorderModule<UnityEngine.UI.RawImage,
        RawImageRecorderModule.State, RawImageCreate, RawImageDestroy, RawImageUpdate, Empty>
    {
        public struct State
        {
            public Texture Texture;
            public Rect UVRect;
        }

        protected override RawImageCreate CreateCreateSample(ComponentIdentifier id) => new() { Component = id };

        protected override RawImageDestroy CreateDestroySample(ComponentIdentifier id) => new() { Component = id };

        protected override RawImageUpdate CreateUpdateSample(ComponentIdentifier id) => new() { Component = id };

        protected override State ReadState(UnityEngine.UI.RawImage rawImage) =>
            new() { Texture = rawImage.texture, UVRect = rawImage.uvRect };

        protected override void WriteChanges(bool full, ref State r, in State c, UpdateSampleBuilder sample,
            RecorderContext ctx)
        {
            // Render textures and runtime textures are not in the asset bundle; their identifier still tells which
            // texture was shown.
            if (StateDiff.Take(full, ref r.Texture, c.Texture))
                sample.Get().Texture = ctx.GetAssetIdentifierPayload(c.Texture);
            if (StateDiff.Take(full, ref r.UVRect, c.UVRect))
                sample.Get().UvRect = c.UVRect.ToPayload();
        }
    }

    [Preserve]
    public class RawImageGraphicRecorderModule : GraphicRecorderModule<UnityEngine.UI.RawImage>
    {
    }
}
