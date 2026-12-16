using Google.Protobuf.WellKnownTypes;
using PLUME.Base.Module.Unity.Common;
using PLUME.Core.Recorder;
using PLUME.Sample.Unity;
using PLUME.Sample.Unity.UI;
using UnityEngine;
using UnityEngine.Scripting;
using static PLUME.Core.Utils.SampleUtils;

namespace PLUME.Base.Module.Unity.UI.CanvasScaler
{
    [Preserve]
    public class CanvasScalerRecorderModule : PolledComponentRecorderModule<UnityEngine.UI.CanvasScaler,
        CanvasScalerRecorderModule.State, CanvasScalerCreate, CanvasScalerDestroy, CanvasScalerUpdate, Empty>
    {
        public struct State
        {
            public bool Enabled;
            public UnityEngine.UI.CanvasScaler.ScaleMode UiScaleMode;
            public float ReferencePixelsPerUnit;
            public float ScaleFactor;
            public Vector2 ReferenceResolution;
            public UnityEngine.UI.CanvasScaler.ScreenMatchMode ScreenMatchMode;
            public float MatchWidthOrHeight;
            public UnityEngine.UI.CanvasScaler.Unit PhysicalUnit;
            public float FallbackScreenDpi;
            public float DefaultSpriteDpi;
            public float DynamicPixelsPerUnit;
        }

        protected override CanvasScalerCreate CreateCreateSample(ComponentIdentifier id) => new() { Component = id };

        protected override CanvasScalerDestroy CreateDestroySample(ComponentIdentifier id) => new() { Component = id };

        protected override CanvasScalerUpdate CreateUpdateSample(ComponentIdentifier id) => new() { Component = id };

        protected override State ReadState(UnityEngine.UI.CanvasScaler scaler) => new()
        {
            Enabled = scaler.enabled,
            UiScaleMode = scaler.uiScaleMode,
            ReferencePixelsPerUnit = scaler.referencePixelsPerUnit,
            ScaleFactor = scaler.scaleFactor,
            ReferenceResolution = scaler.referenceResolution,
            ScreenMatchMode = scaler.screenMatchMode,
            MatchWidthOrHeight = scaler.matchWidthOrHeight,
            PhysicalUnit = scaler.physicalUnit,
            FallbackScreenDpi = scaler.fallbackScreenDPI,
            DefaultSpriteDpi = scaler.defaultSpriteDPI,
            DynamicPixelsPerUnit = scaler.dynamicPixelsPerUnit
        };

        protected override void WriteChanges(bool full, ref State r, in State c, UpdateSampleBuilder sample,
            RecorderContext ctx)
        {
            if (StateDiff.Take(full, ref r.Enabled, c.Enabled))
                sample.Get().Enabled = c.Enabled;
            if (StateDiff.Take(full, ref r.UiScaleMode, c.UiScaleMode))
                sample.Get().UiScaleMode = c.UiScaleMode.ToPayload();
            if (StateDiff.Take(full, ref r.ReferencePixelsPerUnit, c.ReferencePixelsPerUnit))
                sample.Get().ReferencePixelsPerUnit = c.ReferencePixelsPerUnit;
            if (StateDiff.Take(full, ref r.ScaleFactor, c.ScaleFactor))
                sample.Get().ScaleFactor = c.ScaleFactor;
            if (StateDiff.Take(full, ref r.ReferenceResolution, c.ReferenceResolution))
                sample.Get().ReferenceResolution = c.ReferenceResolution.ToPayload();
            if (StateDiff.Take(full, ref r.ScreenMatchMode, c.ScreenMatchMode))
                sample.Get().ScreenMatchMode = c.ScreenMatchMode.ToPayload();
            if (StateDiff.Take(full, ref r.MatchWidthOrHeight, c.MatchWidthOrHeight))
                sample.Get().MatchWidthOrHeight = c.MatchWidthOrHeight;
            if (StateDiff.Take(full, ref r.PhysicalUnit, c.PhysicalUnit))
                sample.Get().PhysicalUnit = c.PhysicalUnit.ToPayload();
            if (StateDiff.Take(full, ref r.FallbackScreenDpi, c.FallbackScreenDpi))
                sample.Get().FallbackScreenDpi = c.FallbackScreenDpi;
            if (StateDiff.Take(full, ref r.DefaultSpriteDpi, c.DefaultSpriteDpi))
                sample.Get().DefaultSpriteDpi = c.DefaultSpriteDpi;
            if (StateDiff.Take(full, ref r.DynamicPixelsPerUnit, c.DynamicPixelsPerUnit))
                sample.Get().DynamicPixelsPerUnit = c.DynamicPixelsPerUnit;
        }
    }
}
