#if CORE_RP_ENABLED
using Google.Protobuf.WellKnownTypes;
using PLUME.Base.Module.Unity.Common;
using PLUME.Core.Recorder;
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

        protected override void WriteChanges(bool full, ref State r, in State c, UpdateSampleBuilder sample,
            RecorderContext ctx)
        {
            if (StateDiff.Take(full, ref r.Enabled, c.Enabled))
                sample.Get().Enabled = c.Enabled;
            if (StateDiff.Take(full, ref r.LensFlareData, c.LensFlareData))
                sample.Get().LensFlareData = ctx.GetAssetIdentifierPayload(c.LensFlareData);
            if (StateDiff.Take(full, ref r.Intensity, c.Intensity))
                sample.Get().Intensity = c.Intensity;
            if (StateDiff.Take(full, ref r.Scale, c.Scale))
                sample.Get().Scale = c.Scale;
            if (StateDiff.Take(full, ref r.MaxAttenuationDistance, c.MaxAttenuationDistance))
                sample.Get().MaxAttenuationDistance = c.MaxAttenuationDistance;
            if (StateDiff.Take(full, ref r.MaxAttenuationScale, c.MaxAttenuationScale))
                sample.Get().MaxAttenuationScale = c.MaxAttenuationScale;
            if (StateDiff.Take(full, ref r.DistanceAttenuationCurve, c.DistanceAttenuationCurve))
                sample.Get().DistanceAttenuationCurve = c.DistanceAttenuationCurve.ToPayload();
            if (StateDiff.Take(full, ref r.ScaleByDistanceCurve, c.ScaleByDistanceCurve))
                sample.Get().ScaleByDistanceCurve = c.ScaleByDistanceCurve.ToPayload();
            if (StateDiff.Take(full, ref r.AttenuationByLightShape, c.AttenuationByLightShape))
                sample.Get().AttenuationByLightShape = c.AttenuationByLightShape;
            if (StateDiff.Take(full, ref r.RadialScreenAttenuationCurve, c.RadialScreenAttenuationCurve))
                sample.Get().RadialScreenAttenuationCurve = c.RadialScreenAttenuationCurve.ToPayload();
            if (StateDiff.Take(full, ref r.UseOcclusion, c.UseOcclusion))
                sample.Get().UseOcclusion = c.UseOcclusion;
            if (StateDiff.Take(full, ref r.OcclusionRadius, c.OcclusionRadius))
                sample.Get().OcclusionRadius = c.OcclusionRadius;
            if (StateDiff.Take(full, ref r.SampleCount, c.SampleCount))
                sample.Get().SampleCount = c.SampleCount;
            if (StateDiff.Take(full, ref r.OcclusionOffset, c.OcclusionOffset))
                sample.Get().OcclusionOffset = c.OcclusionOffset;
            if (StateDiff.Take(full, ref r.AllowOffScreen, c.AllowOffScreen))
                sample.Get().AllowOffScreen = c.AllowOffScreen;
            if (StateDiff.Take(full, ref r.VolumetricCloudOcclusion, c.VolumetricCloudOcclusion))
                sample.Get().VolumetricCloudOcclusion = c.VolumetricCloudOcclusion;
        }
    }
}
#endif
