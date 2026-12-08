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
using InfluenceVolume = PLUME.Sample.Unity.HDRP.InfluenceVolume;

namespace PLUME.Base.Module.Unity.HDRP
{
    [Preserve]
    public class HDAdditionalReflectionDataRecorderModule : PolledComponentRecorderModule<HDAdditionalReflectionData,
        HDAdditionalReflectionDataRecorderModule.State, HDAdditionalReflectionDataCreate,
        HDAdditionalReflectionDataDestroy, HDAdditionalReflectionDataUpdate, Empty>
    {
        public struct State
        {
            public bool Enabled;
            public ProbeSettings.Mode Mode;
            public Texture BakedTexture;
            public Texture CustomTexture;
            public float Multiplier;
            public float Weight;
            public float FadeDistance;
            public float RangeCompressionFactor;
            public uint LightLayers;
            public ReflectionProxyVolumeComponent ProxyVolume;
            public Influence Influence;
        }

        public struct Influence
        {
            public UnityEngine.Rendering.HighDefinition.InfluenceShape Shape;
            public Vector3 BoxSize;
            public Vector3 BoxBlendDistancePositive;
            public Vector3 BoxBlendDistanceNegative;
            public Vector3 BoxBlendNormalDistancePositive;
            public Vector3 BoxBlendNormalDistanceNegative;
            public Vector3 BoxSideFadePositive;
            public Vector3 BoxSideFadeNegative;
            public float SphereRadius;
            public float SphereBlendDistance;
            public float SphereBlendNormalDistance;
        }

        protected override bool PollOnlyChanged => true;

        protected override HDAdditionalReflectionDataCreate CreateCreateSample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override HDAdditionalReflectionDataDestroy CreateDestroySample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override HDAdditionalReflectionDataUpdate CreateUpdateSample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override State ReadState(HDAdditionalReflectionData probe)
        {
            var influence = probe.influenceVolume;

            return new State
            {
                Enabled = probe.enabled,
                Mode = probe.mode,
                BakedTexture = probe.bakedTexture,
                CustomTexture = probe.customTexture,
                Multiplier = probe.multiplier,
                Weight = probe.weight,
                FadeDistance = probe.fadeDistance,
                RangeCompressionFactor = probe.rangeCompressionFactor,
                LightLayers = probe.lightLayersAsUInt,
                ProxyVolume = probe.proxyVolume,
                Influence = new Influence
                {
                    Shape = influence.shape,
                    BoxSize = influence.boxSize,
                    BoxBlendDistancePositive = influence.boxBlendDistancePositive,
                    BoxBlendDistanceNegative = influence.boxBlendDistanceNegative,
                    BoxBlendNormalDistancePositive = influence.boxBlendNormalDistancePositive,
                    BoxBlendNormalDistanceNegative = influence.boxBlendNormalDistanceNegative,
                    BoxSideFadePositive = influence.boxSideFadePositive,
                    BoxSideFadeNegative = influence.boxSideFadeNegative,
                    SphereRadius = influence.sphereRadius,
                    SphereBlendDistance = influence.sphereBlendDistance,
                    SphereBlendNormalDistance = influence.sphereBlendNormalDistance
                }
            };
        }

        protected override void WriteChanges(bool full, ref State r, in State c, UpdateSampleBuilder sample,
            RecorderContext ctx)
        {
            if (StateDiff.Take(full, ref r.Enabled, c.Enabled))
                sample.Get().Enabled = c.Enabled;
            if (StateDiff.Take(full, ref r.Mode, c.Mode))
                sample.Get().Mode = c.Mode.ToPayload();
            if (StateDiff.Take(full, ref r.BakedTexture, c.BakedTexture))
                sample.Get().BakedTexture = ctx.GetAssetIdentifierPayload(c.BakedTexture);
            if (StateDiff.Take(full, ref r.CustomTexture, c.CustomTexture))
                sample.Get().CustomTexture = ctx.GetAssetIdentifierPayload(c.CustomTexture);
            if (StateDiff.Take(full, ref r.Multiplier, c.Multiplier))
                sample.Get().Multiplier = c.Multiplier;
            if (StateDiff.Take(full, ref r.Weight, c.Weight))
                sample.Get().Weight = c.Weight;
            if (StateDiff.Take(full, ref r.FadeDistance, c.FadeDistance))
                sample.Get().FadeDistance = c.FadeDistance;
            if (StateDiff.Take(full, ref r.RangeCompressionFactor, c.RangeCompressionFactor))
                sample.Get().RangeCompressionFactor = c.RangeCompressionFactor;
            if (StateDiff.Take(full, ref r.LightLayers, c.LightLayers))
                sample.Get().LightLayers = c.LightLayers;
            if (StateDiff.Take(full, ref r.ProxyVolume, c.ProxyVolume))
                sample.Get().ProxyVolume = ctx.GetComponentIdentifierPayload(c.ProxyVolume);
            if (full || InfluenceChanged(r.Influence, c.Influence))
            {
                r.Influence = c.Influence;
                sample.Get().InfluenceVolume = ToPayload(c.Influence);
            }
        }

        private static bool InfluenceChanged(in Influence p, in Influence c) =>
            p.Shape != c.Shape ||
            StateDiff.Changed(p.BoxSize, c.BoxSize) ||
            StateDiff.Changed(p.BoxBlendDistancePositive, c.BoxBlendDistancePositive) ||
            StateDiff.Changed(p.BoxBlendDistanceNegative, c.BoxBlendDistanceNegative) ||
            StateDiff.Changed(p.BoxBlendNormalDistancePositive, c.BoxBlendNormalDistancePositive) ||
            StateDiff.Changed(p.BoxBlendNormalDistanceNegative, c.BoxBlendNormalDistanceNegative) ||
            StateDiff.Changed(p.BoxSideFadePositive, c.BoxSideFadePositive) ||
            StateDiff.Changed(p.BoxSideFadeNegative, c.BoxSideFadeNegative) ||
            StateDiff.Changed(p.SphereRadius, c.SphereRadius) ||
            StateDiff.Changed(p.SphereBlendDistance, c.SphereBlendDistance) ||
            StateDiff.Changed(p.SphereBlendNormalDistance, c.SphereBlendNormalDistance);

        private static InfluenceVolume ToPayload(in Influence influence) => new()
        {
            Shape = influence.Shape.ToPayload(),
            BoxSize = influence.BoxSize.ToPayload(),
            BoxBlendDistancePositive = influence.BoxBlendDistancePositive.ToPayload(),
            BoxBlendDistanceNegative = influence.BoxBlendDistanceNegative.ToPayload(),
            BoxBlendNormalDistancePositive = influence.BoxBlendNormalDistancePositive.ToPayload(),
            BoxBlendNormalDistanceNegative = influence.BoxBlendNormalDistanceNegative.ToPayload(),
            BoxSideFadePositive = influence.BoxSideFadePositive.ToPayload(),
            BoxSideFadeNegative = influence.BoxSideFadeNegative.ToPayload(),
            SphereRadius = influence.SphereRadius,
            SphereBlendDistance = influence.SphereBlendDistance,
            SphereBlendNormalDistance = influence.SphereBlendNormalDistance
        };
    }
}
#endif
