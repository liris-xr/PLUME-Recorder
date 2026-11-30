#if CORE_RP_ENABLED
using Google.Protobuf.WellKnownTypes;
using PLUME.Base.Module.Unity.Common;
using PLUME.Sample.Unity;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Scripting;
using static PLUME.Core.Utils.SampleUtils;

namespace PLUME.Base.Module.Unity.LensFlares
{
    [Preserve]
    public class LensFlareRecorderModule : PolledComponentRecorderModule<LensFlareComponentSRP,
        LensFlareRecorderModule.State, LensFlareCreate, LensFlareDestroy, LensFlareUpdate, Empty>
    {
        public struct State
        {
            public bool Enabled;
            public LensFlareDataSRP LensFlareData;
            public float Intensity;
            public float Scale;
            public float MaxAttenuationDistance;
            public float MaxAttenuationScale;
            public AnimationCurve DistanceAttenuationCurve;
            public AnimationCurve ScaleByDistanceCurve;
            public bool AttenuationByLightShape;
            public AnimationCurve RadialScreenAttenuationCurve;
            public bool UseOcclusion;
            public float OcclusionRadius;
            public uint SampleCount;
            public float OcclusionOffset;
            public bool AllowOffScreen;
            public bool VolumetricCloudOcclusion;
        }

        protected override bool PollOnlyChanged => true;

        protected override LensFlareCreate CreateCreateSample(ComponentIdentifier id) => new() { Component = id };

        protected override LensFlareDestroy CreateDestroySample(ComponentIdentifier id) => new() { Component = id };

        protected override LensFlareUpdate CreateUpdateSample(ComponentIdentifier id) => new() { Component = id };

        protected override State ReadState(LensFlareComponentSRP flare) => new()
        {
            Enabled = flare.enabled,
            LensFlareData = flare.lensFlareData,
            Intensity = flare.intensity,
            Scale = flare.scale,
            MaxAttenuationDistance = flare.maxAttenuationDistance,
            MaxAttenuationScale = flare.maxAttenuationScale,
            DistanceAttenuationCurve = flare.distanceAttenuationCurve,
            ScaleByDistanceCurve = flare.scaleByDistanceCurve,
            AttenuationByLightShape = flare.attenuationByLightShape,
            RadialScreenAttenuationCurve = flare.radialScreenAttenuationCurve,
            UseOcclusion = flare.useOcclusion,
            OcclusionRadius = flare.occlusionRadius,
            SampleCount = flare.sampleCount,
            OcclusionOffset = flare.occlusionOffset,
            AllowOffScreen = flare.allowOffScreen,
#if UNITY_6000_0_OR_NEWER
            VolumetricCloudOcclusion = flare.environmentOcclusion
#else
            VolumetricCloudOcclusion = flare.volumetricCloudOcclusion
#endif
        };

        protected override void WriteChanges(bool has, in State p, in State c, UpdateSampleBuilder sample)
        {
            if (StateDiff.Changed(has, p.Enabled, c.Enabled))
                sample.Get().Enabled = c.Enabled;
            if (StateDiff.Changed(has, p.LensFlareData, c.LensFlareData))
                sample.Get().LensFlareData = GetAssetIdentifierPayload(c.LensFlareData);
            if (StateDiff.Changed(has, p.Intensity, c.Intensity))
                sample.Get().Intensity = c.Intensity;
            if (StateDiff.Changed(has, p.Scale, c.Scale))
                sample.Get().Scale = c.Scale;
            if (StateDiff.Changed(has, p.MaxAttenuationDistance, c.MaxAttenuationDistance))
                sample.Get().MaxAttenuationDistance = c.MaxAttenuationDistance;
            if (StateDiff.Changed(has, p.MaxAttenuationScale, c.MaxAttenuationScale))
                sample.Get().MaxAttenuationScale = c.MaxAttenuationScale;
            if (StateDiff.Changed(has, p.DistanceAttenuationCurve, c.DistanceAttenuationCurve))
                sample.Get().DistanceAttenuationCurve = c.DistanceAttenuationCurve.ToPayload();
            if (StateDiff.Changed(has, p.ScaleByDistanceCurve, c.ScaleByDistanceCurve))
                sample.Get().ScaleByDistanceCurve = c.ScaleByDistanceCurve.ToPayload();
            if (StateDiff.Changed(has, p.AttenuationByLightShape, c.AttenuationByLightShape))
                sample.Get().AttenuationByLightShape = c.AttenuationByLightShape;
            if (StateDiff.Changed(has, p.RadialScreenAttenuationCurve, c.RadialScreenAttenuationCurve))
                sample.Get().RadialScreenAttenuationCurve = c.RadialScreenAttenuationCurve.ToPayload();
            if (StateDiff.Changed(has, p.UseOcclusion, c.UseOcclusion))
                sample.Get().UseOcclusion = c.UseOcclusion;
            if (StateDiff.Changed(has, p.OcclusionRadius, c.OcclusionRadius))
                sample.Get().OcclusionRadius = c.OcclusionRadius;
            if (!has || p.SampleCount != c.SampleCount)
                sample.Get().SampleCount = c.SampleCount;
            if (StateDiff.Changed(has, p.OcclusionOffset, c.OcclusionOffset))
                sample.Get().OcclusionOffset = c.OcclusionOffset;
            if (StateDiff.Changed(has, p.AllowOffScreen, c.AllowOffScreen))
                sample.Get().AllowOffScreen = c.AllowOffScreen;
            if (StateDiff.Changed(has, p.VolumetricCloudOcclusion, c.VolumetricCloudOcclusion))
                sample.Get().VolumetricCloudOcclusion = c.VolumetricCloudOcclusion;
        }
    }
}
#endif
