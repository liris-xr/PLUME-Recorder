using Google.Protobuf.WellKnownTypes;
using PLUME.Base.Module.Unity.Common;
using PLUME.Core.Recorder;
using PLUME.Sample.Unity;
using PLUME.Sample.Unity.UI;
using UnityEngine;
using UnityEngine.Scripting;
using static PLUME.Core.Utils.SampleUtils;

namespace PLUME.Base.Module.Unity.UI.CanvasRenderer
{
    [Preserve]
    public class CanvasRendererRecorderModule : PolledComponentRecorderModule<UnityEngine.CanvasRenderer,
        CanvasRendererRecorderModule.State, CanvasRendererCreate, CanvasRendererDestroy, CanvasRendererUpdate, Empty>
    {
        public struct State
        {
            public bool CullTransparentMesh;
            public Color Color;
        }

        protected override CanvasRendererCreate CreateCreateSample(ComponentIdentifier id) => new() { Component = id };

        protected override CanvasRendererDestroy CreateDestroySample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override CanvasRendererUpdate CreateUpdateSample(ComponentIdentifier id) => new() { Component = id };

        protected override State ReadState(UnityEngine.CanvasRenderer canvasRenderer) => new()
        {
            CullTransparentMesh = canvasRenderer.cullTransparentMesh,
            Color = canvasRenderer.GetColor()
        };

        protected override void WriteChanges(bool full, ref State r, in State c, UpdateSampleBuilder sample,
            RecorderContext ctx)
        {
            if (StateDiff.Take(full, ref r.CullTransparentMesh, c.CullTransparentMesh))
                sample.Get().CullTransparentMesh = c.CullTransparentMesh;
            // Selectable color tint transitions and CrossFadeColor/CrossFadeAlpha tweens only write this color.
            if (StateDiff.Take(full, ref r.Color, c.Color))
                sample.Get().Color = c.Color.ToPayload();
        }
    }
}
