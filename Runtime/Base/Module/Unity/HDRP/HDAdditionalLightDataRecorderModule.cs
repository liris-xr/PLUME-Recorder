#if HDRP_ENABLED
using Google.Protobuf.WellKnownTypes;
using PLUME.Base.Module.Unity.Common;
using PLUME.Core.Recorder;
using PLUME.Sample.Unity;
using PLUME.Sample.Unity.HDRP;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.Scripting;
using static PLUME.Core.Utils.SampleUtils;

namespace PLUME.Base.Module.Unity.HDRP
{
    [Preserve]
    public class HDAdditionalLightDataRecorderModule : PolledComponentRecorderModule<HDAdditionalLightData,
        HDAdditionalLightDataRecorderModule.State, HDAdditionalLightDataCreate, HDAdditionalLightDataDestroy,
        HDAdditionalLightDataUpdate, Empty>
    {
        public struct State
        {
            public bool Enabled;
            public bool InteractsWithSky;
            public bool AffectDiffuse;
            public bool AffectSpecular;
            public bool AffectsVolumetric;
            public float LightDimmer;
            public float VolumetricDimmer;
            public float ShadowDimmer;
            public float VolumetricShadowDimmer;
            public float VolumetricFadeDistance;
            public float ShapeRadius;
            public bool ApplyRangeAttenuation;
            public Color SurfaceTint;
            public Color ShadowTint;
        }

        protected override bool PollOnlyChanged => true;

        protected override HDAdditionalLightDataCreate CreateCreateSample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override HDAdditionalLightDataDestroy CreateDestroySample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override HDAdditionalLightDataUpdate CreateUpdateSample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override State ReadState(HDAdditionalLightData lightData) => new()
        {
            Enabled = lightData.enabled,
            InteractsWithSky = lightData.interactsWithSky,
            AffectDiffuse = lightData.affectDiffuse,
            AffectSpecular = lightData.affectSpecular,
            AffectsVolumetric = lightData.affectsVolumetric,
            LightDimmer = lightData.lightDimmer,
            VolumetricDimmer = lightData.volumetricDimmer,
            ShadowDimmer = lightData.shadowDimmer,
            VolumetricShadowDimmer = lightData.volumetricShadowDimmer,
            VolumetricFadeDistance = lightData.volumetricFadeDistance,
            ShapeRadius = lightData.shapeRadius,
            ApplyRangeAttenuation = lightData.applyRangeAttenuation,
            SurfaceTint = lightData.surfaceTint,
            ShadowTint = lightData.shadowTint
        };

        protected override void WriteChanges(bool full, ref State r, in State c, UpdateSampleBuilder sample,
            RecorderContext ctx)
        {
            if (StateDiff.Take(full, ref r.Enabled, c.Enabled))
                sample.Get().Enabled = c.Enabled;
            if (StateDiff.Take(full, ref r.InteractsWithSky, c.InteractsWithSky))
                sample.Get().InteractsWithSky = c.InteractsWithSky;
            if (StateDiff.Take(full, ref r.AffectDiffuse, c.AffectDiffuse))
                sample.Get().AffectDiffuse = c.AffectDiffuse;
            if (StateDiff.Take(full, ref r.AffectSpecular, c.AffectSpecular))
                sample.Get().AffectSpecular = c.AffectSpecular;
            if (StateDiff.Take(full, ref r.AffectsVolumetric, c.AffectsVolumetric))
                sample.Get().AffectsVolumetric = c.AffectsVolumetric;
            if (StateDiff.Take(full, ref r.LightDimmer, c.LightDimmer))
                sample.Get().LightDimmer = c.LightDimmer;
            if (StateDiff.Take(full, ref r.VolumetricDimmer, c.VolumetricDimmer))
                sample.Get().VolumetricDimmer = c.VolumetricDimmer;
            if (StateDiff.Take(full, ref r.ShadowDimmer, c.ShadowDimmer))
                sample.Get().ShadowDimmer = c.ShadowDimmer;
            if (StateDiff.Take(full, ref r.VolumetricShadowDimmer, c.VolumetricShadowDimmer))
                sample.Get().VolumetricShadowDimmer = c.VolumetricShadowDimmer;
            if (StateDiff.Take(full, ref r.VolumetricFadeDistance, c.VolumetricFadeDistance))
                sample.Get().VolumetricFadeDistance = c.VolumetricFadeDistance;
            if (StateDiff.Take(full, ref r.ShapeRadius, c.ShapeRadius))
                sample.Get().ShapeRadius = c.ShapeRadius;
            if (StateDiff.Take(full, ref r.ApplyRangeAttenuation, c.ApplyRangeAttenuation))
                sample.Get().ApplyRangeAttenuation = c.ApplyRangeAttenuation;
            if (StateDiff.Take(full, ref r.SurfaceTint, c.SurfaceTint))
                sample.Get().SurfaceTint = c.SurfaceTint.ToPayload();
            if (StateDiff.Take(full, ref r.ShadowTint, c.ShadowTint))
                sample.Get().ShadowTint = c.ShadowTint.ToPayload();
        }
    }
}
#endif
