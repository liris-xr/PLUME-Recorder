using Google.Protobuf.WellKnownTypes;
using PLUME.Base.Module.Unity.Common;
using PLUME.Core.Object.SafeRef;
using PLUME.Core.Recorder;
using PLUME.Sample.Unity;
using PLUME.Sample.Unity.UI;
using UnityEngine;
using UnityEngine.Scripting;
using static PLUME.Core.Utils.SampleUtils;

namespace PLUME.Base.Module.Unity.UI.Effects
{
    /// <summary>Records Shadow and Outline mesh effects (Outline derives from Shadow).</summary>
    [Preserve]
    public class ShadowRecorderModule : PolledComponentRecorderModule<UnityEngine.UI.Shadow,
        ShadowRecorderModule.State, ShadowCreate, ShadowDestroy, ShadowUpdate, Empty>
    {
        public struct State
        {
            public bool Enabled;
            public Color EffectColor;
            public Vector2 EffectDistance;
            public bool UseGraphicAlpha;
        }

        // The component whose creation sample is being built: the sample tells a Shadow from an Outline.
        private UnityEngine.UI.Shadow _created;

        protected override void OnObjectMarkedCreated(IComponentSafeRef<UnityEngine.UI.Shadow> objSafeRef,
            RecorderContext ctx)
        {
            _created = objSafeRef.Component;
            base.OnObjectMarkedCreated(objSafeRef, ctx);
            _created = null;
        }

        protected override ShadowCreate CreateCreateSample(ComponentIdentifier id) =>
            new() { Component = id, Outline = _created is UnityEngine.UI.Outline };

        protected override ShadowDestroy CreateDestroySample(ComponentIdentifier id) => new() { Component = id };

        protected override ShadowUpdate CreateUpdateSample(ComponentIdentifier id) => new() { Component = id };

        protected override State ReadState(UnityEngine.UI.Shadow shadow) => new()
        {
            Enabled = shadow.enabled,
            EffectColor = shadow.effectColor,
            EffectDistance = shadow.effectDistance,
            UseGraphicAlpha = shadow.useGraphicAlpha
        };

        protected override void WriteChanges(bool full, ref State r, in State c, UpdateSampleBuilder sample,
            RecorderContext ctx)
        {
            if (StateDiff.Take(full, ref r.Enabled, c.Enabled))
                sample.Get().Enabled = c.Enabled;
            if (StateDiff.Take(full, ref r.EffectColor, c.EffectColor))
                sample.Get().EffectColor = c.EffectColor.ToPayload();
            if (StateDiff.Take(full, ref r.EffectDistance, c.EffectDistance))
                sample.Get().EffectDistance = c.EffectDistance.ToPayload();
            if (StateDiff.Take(full, ref r.UseGraphicAlpha, c.UseGraphicAlpha))
                sample.Get().UseGraphicAlpha = c.UseGraphicAlpha;
        }
    }
}
