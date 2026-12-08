using Google.Protobuf.WellKnownTypes;
using PLUME.Base.Module.Unity.Common;
using PLUME.Core.Recorder;
using PLUME.Sample.Unity;
using PLUME.Sample.Unity.UI;
using UnityEngine;
using UnityEngine.Scripting;
using static PLUME.Core.Utils.SampleUtils;

namespace PLUME.Base.Module.Unity.UI.Canvas
{
    /// <summary>
    /// Polled every frame: a canvas scaler writes the scale factor, and enabling and disabling a canvas is a common way
    /// to show and hide a whole UI.
    /// </summary>
    [Preserve]
    public class CanvasRecorderModule : PolledComponentRecorderModule<UnityEngine.Canvas, CanvasRecorderModule.State,
        CanvasCreate, CanvasDestroy, CanvasUpdate, Empty>
    {
        public struct State
        {
            public bool Enabled;
            public UnityEngine.RenderMode RenderMode;
            public float ScaleFactor;
            public float ReferencePixelsPerUnit;
            public bool OverridePixelPerfect;
            public bool VertexColorAlwaysGammaSpace;
            public bool PixelPerfect;
            public float PlaneDistance;
            public bool OverrideSorting;
            public int SortingOrder;
            public int TargetDisplay;
            public int SortingLayerId;
            public UnityEngine.AdditionalCanvasShaderChannels AdditionalShaderChannels;
            public string SortingLayerName;
            public UnityEngine.StandaloneRenderResize UpdateRectTransformForStandalone;
            public UnityEngine.Camera WorldCamera;
            public float NormalizedSortingGridSize;
        }

        protected override CanvasCreate CreateCreateSample(ComponentIdentifier id) => new() { Component = id };

        protected override CanvasDestroy CreateDestroySample(ComponentIdentifier id) => new() { Component = id };

        protected override CanvasUpdate CreateUpdateSample(ComponentIdentifier id) => new() { Component = id };

        protected override State ReadState(UnityEngine.Canvas canvas) => new()
        {
            Enabled = canvas.enabled,
            RenderMode = canvas.renderMode,
            ScaleFactor = canvas.scaleFactor,
            ReferencePixelsPerUnit = canvas.referencePixelsPerUnit,
            OverridePixelPerfect = canvas.overridePixelPerfect,
            VertexColorAlwaysGammaSpace = canvas.vertexColorAlwaysGammaSpace,
            PixelPerfect = canvas.pixelPerfect,
            PlaneDistance = canvas.planeDistance,
            OverrideSorting = canvas.overrideSorting,
            SortingOrder = canvas.sortingOrder,
            TargetDisplay = canvas.targetDisplay,
            SortingLayerId = canvas.sortingLayerID,
            AdditionalShaderChannels = canvas.additionalShaderChannels,
            SortingLayerName = canvas.sortingLayerName,
            UpdateRectTransformForStandalone = canvas.updateRectTransformForStandalone,
            WorldCamera = canvas.worldCamera,
            NormalizedSortingGridSize = canvas.normalizedSortingGridSize
        };

        protected override void WriteChanges(bool full, ref State r, in State c, UpdateSampleBuilder sample,
            RecorderContext ctx)
        {
            if (StateDiff.Take(full, ref r.Enabled, c.Enabled))
                sample.Get().Enabled = c.Enabled;
            if (StateDiff.Take(full, ref r.RenderMode, c.RenderMode))
                sample.Get().RenderMode = c.RenderMode.ToPayload();
            if (StateDiff.Take(full, ref r.ScaleFactor, c.ScaleFactor))
                sample.Get().ScaleFactor = c.ScaleFactor;
            if (StateDiff.Take(full, ref r.ReferencePixelsPerUnit, c.ReferencePixelsPerUnit))
                sample.Get().ReferencePixelsPerUnit = c.ReferencePixelsPerUnit;
            if (StateDiff.Take(full, ref r.OverridePixelPerfect, c.OverridePixelPerfect))
                sample.Get().OverridePixelPerfect = c.OverridePixelPerfect;
            if (StateDiff.Take(full, ref r.VertexColorAlwaysGammaSpace, c.VertexColorAlwaysGammaSpace))
                sample.Get().VertexColorAlwaysGammaSpace = c.VertexColorAlwaysGammaSpace;
            if (StateDiff.Take(full, ref r.PixelPerfect, c.PixelPerfect))
                sample.Get().PixelPerfect = c.PixelPerfect;
            if (StateDiff.Take(full, ref r.PlaneDistance, c.PlaneDistance))
                sample.Get().PlaneDistance = c.PlaneDistance;
            if (StateDiff.Take(full, ref r.OverrideSorting, c.OverrideSorting))
                sample.Get().OverrideSorting = c.OverrideSorting;
            if (StateDiff.Take(full, ref r.SortingOrder, c.SortingOrder))
                sample.Get().SortingOrder = c.SortingOrder;
            if (StateDiff.Take(full, ref r.TargetDisplay, c.TargetDisplay))
                sample.Get().TargetDisplay = c.TargetDisplay;
            if (StateDiff.Take(full, ref r.SortingLayerId, c.SortingLayerId))
                sample.Get().SortingLayerId = c.SortingLayerId;
            if (StateDiff.Take(full, ref r.AdditionalShaderChannels, c.AdditionalShaderChannels))
                sample.Get().AdditionalShaderChannels = (uint)c.AdditionalShaderChannels;
            if (StateDiff.Take(full, ref r.SortingLayerName, c.SortingLayerName))
                sample.Get().SortingLayerName = c.SortingLayerName;
            if (StateDiff.Take(full, ref r.UpdateRectTransformForStandalone, c.UpdateRectTransformForStandalone))
                sample.Get().UpdateRectTransformForStandalone = c.UpdateRectTransformForStandalone.ToPayload();
            if (StateDiff.Take(full, ref r.WorldCamera, c.WorldCamera))
                sample.Get().WorldCamera = ctx.GetComponentIdentifierPayload(c.WorldCamera);
            if (StateDiff.Take(full, ref r.NormalizedSortingGridSize, c.NormalizedSortingGridSize))
                sample.Get().NormalizedSortingGridSize = c.NormalizedSortingGridSize;
        }
    }
}
