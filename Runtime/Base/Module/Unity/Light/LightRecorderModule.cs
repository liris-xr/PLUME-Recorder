using Google.Protobuf.WellKnownTypes;
using PLUME.Base.Module.Unity.Common;
using PLUME.Sample.Unity;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Scripting;
using static PLUME.Core.Utils.SampleUtils;

namespace PLUME.Base.Module.Unity.Light
{
    [Preserve]
    public class LightRecorderModule : PolledComponentRecorderModule<UnityEngine.Light, LightRecorderModule.State,
        LightCreate, LightDestroy, LightUpdate, Empty>
    {
        public struct State
        {
            public UnityEngine.Light Light;
            public bool Enabled;
            public UnityEngine.LightType Type;
            public UnityEngine.LightShape Shape;
            public float Intensity;
            public float BounceIntensity;
            public float Range;
            public Color Color;
            public float ColorTemperature;
            public bool UseColorTemperature;
            public float SpotAngle;
            public float InnerSpotAngle;
            public UnityEngine.LightShadows Shadows;
            public float ShadowStrength;
            public UnityEngine.Rendering.LightShadowResolution ShadowResolution;
            public Matrix4x4 ShadowMatrixOverride;
            public bool UseShadowMatrixOverride;
            public float ShadowBias;
            public float ShadowNormalBias;
            public float ShadowNearPlane;
            public bool UseViewFrustumForShadowCasterCull;
            public int ShadowCustomResolution;
            public UnityEngine.LightShadowCasterMode LightShadowCasterMode;
            public int RenderingLayerMask;
            public int CullingMask;
            public Vector4 BoundingSphereOverride;
            public bool UseBoundingSphereOverride;
            public Texture Cookie;
            public float CookieSize;
            public Flare Flare;
#if UNITY_6000_0_OR_NEWER
            public UnityEngine.Rendering.LightUnit LightUnit;
#endif
        }

        protected override bool PollOnlyChanged => true;

        protected override LightCreate CreateCreateSample(ComponentIdentifier id) => new() { Component = id };

        protected override LightDestroy CreateDestroySample(ComponentIdentifier id) => new() { Component = id };

        protected override LightUpdate CreateUpdateSample(ComponentIdentifier id) => new() { Component = id };

        protected override State ReadState(UnityEngine.Light light) => new()
        {
            Light = light,
            Enabled = light.enabled,
            Type = light.type,
            Shape = light.shape,
            Intensity = light.intensity,
            BounceIntensity = light.bounceIntensity,
            Range = light.range,
            Color = light.color,
            ColorTemperature = light.colorTemperature,
            UseColorTemperature = light.useColorTemperature,
            SpotAngle = light.spotAngle,
            InnerSpotAngle = light.innerSpotAngle,
            Shadows = light.shadows,
            ShadowStrength = light.shadowStrength,
            ShadowResolution = light.shadowResolution,
            ShadowMatrixOverride = light.shadowMatrixOverride,
            UseShadowMatrixOverride = light.useShadowMatrixOverride,
            ShadowBias = light.shadowBias,
            ShadowNormalBias = light.shadowNormalBias,
            ShadowNearPlane = light.shadowNearPlane,
            UseViewFrustumForShadowCasterCull = light.useViewFrustumForShadowCasterCull,
            ShadowCustomResolution = light.shadowCustomResolution,
            LightShadowCasterMode = light.lightShadowCasterMode,
            RenderingLayerMask = light.renderingLayerMask,
            CullingMask = light.cullingMask,
            BoundingSphereOverride = light.boundingSphereOverride,
            UseBoundingSphereOverride = light.useBoundingSphereOverride,
            Cookie = light.cookie,
            CookieSize = light.cookieSize,
            Flare = light.flare,
#if UNITY_6000_0_OR_NEWER
            LightUnit = light.lightUnit
#endif
        };

        protected override void WriteChanges(bool has, in State p, in State c, UpdateSampleBuilder sample)
        {
            if (StateDiff.Changed(has, p.Enabled, c.Enabled))
                sample.Get().Enabled = c.Enabled;
            if (StateDiff.Changed(has, (int)p.Type, (int)c.Type))
                sample.Get().Type = c.Type.ToPayload();
            if (StateDiff.Changed(has, (int)p.Shape, (int)c.Shape))
                sample.Get().Shape = c.Shape.ToPayload();
            if (StateDiff.Changed(has, p.Intensity, c.Intensity))
                sample.Get().Intensity = c.Intensity;
            if (StateDiff.Changed(has, p.BounceIntensity, c.BounceIntensity))
                sample.Get().BounceIntensity = c.BounceIntensity;
            if (StateDiff.Changed(has, p.Range, c.Range))
                sample.Get().Range = c.Range;
            if (StateDiff.Changed(has, p.Color, c.Color))
                sample.Get().Color = c.Color.ToPayload();
            if (StateDiff.Changed(has, p.ColorTemperature, c.ColorTemperature))
                sample.Get().ColorTemperature = c.ColorTemperature;
            if (StateDiff.Changed(has, p.UseColorTemperature, c.UseColorTemperature))
                sample.Get().UseColorTemperature = c.UseColorTemperature;
            if (StateDiff.Changed(has, p.SpotAngle, c.SpotAngle))
                sample.Get().SpotAngle = c.SpotAngle;
            if (StateDiff.Changed(has, p.InnerSpotAngle, c.InnerSpotAngle))
                sample.Get().InnerSpotAngle = c.InnerSpotAngle;
            if (StateDiff.Changed(has, (int)p.Shadows, (int)c.Shadows))
                sample.Get().Shadows = c.Shadows.ToPayload();
            if (StateDiff.Changed(has, p.ShadowStrength, c.ShadowStrength))
                sample.Get().ShadowStrength = c.ShadowStrength;
            if (StateDiff.Changed(has, (int)p.ShadowResolution, (int)c.ShadowResolution))
                sample.Get().ShadowResolution = c.ShadowResolution.ToPayload();
            if ((!has || p.ShadowMatrixOverride != c.ShadowMatrixOverride))
                sample.Get().ShadowMatrixOverride = c.ShadowMatrixOverride.ToPayload();
            if (StateDiff.Changed(has, p.UseShadowMatrixOverride, c.UseShadowMatrixOverride))
                sample.Get().UseShadowMatrixOverride = c.UseShadowMatrixOverride;
            if (StateDiff.Changed(has, p.ShadowBias, c.ShadowBias))
                sample.Get().ShadowBias = c.ShadowBias;
            if (StateDiff.Changed(has, p.ShadowNormalBias, c.ShadowNormalBias))
                sample.Get().ShadowNormalBias = c.ShadowNormalBias;
            if (StateDiff.Changed(has, p.ShadowNearPlane, c.ShadowNearPlane))
                sample.Get().ShadowNearPlane = c.ShadowNearPlane;
            if (StateDiff.Changed(has, p.UseViewFrustumForShadowCasterCull, c.UseViewFrustumForShadowCasterCull))
                sample.Get().UseViewFrustumForShadowCasterCull = c.UseViewFrustumForShadowCasterCull;
            if (StateDiff.Changed(has, p.ShadowCustomResolution, c.ShadowCustomResolution))
                sample.Get().ShadowCustomResolution = c.ShadowCustomResolution;
            if (StateDiff.Changed(has, (int)p.LightShadowCasterMode, (int)c.LightShadowCasterMode))
                sample.Get().LightShadowCasterMode = c.LightShadowCasterMode.ToPayload();
            if (StateDiff.Changed(has, p.RenderingLayerMask, c.RenderingLayerMask))
                sample.Get().RenderingLayerMask = c.RenderingLayerMask;
            if (StateDiff.Changed(has, p.CullingMask, c.CullingMask))
                sample.Get().CullingMask = c.CullingMask;
            if (StateDiff.Changed(has, p.BoundingSphereOverride, c.BoundingSphereOverride))
                sample.Get().BoundingSphereOverride = c.BoundingSphereOverride.ToPayload();
            if (StateDiff.Changed(has, p.UseBoundingSphereOverride, c.UseBoundingSphereOverride))
                sample.Get().UseBoundingSphereOverride = c.UseBoundingSphereOverride;
            if (StateDiff.Changed(has, p.Cookie, c.Cookie))
                sample.Get().Cookie = GetAssetIdentifierPayload(c.Cookie);
            if (StateDiff.Changed(has, p.CookieSize, c.CookieSize))
                sample.Get().CookieSize = c.CookieSize;
            if (StateDiff.Changed(has, p.Flare, c.Flare))
                sample.Get().Flare = GetAssetIdentifierPayload(c.Flare);
#if UNITY_6000_0_OR_NEWER
            if (StateDiff.Changed(has, (int)p.LightUnit, (int)c.LightUnit))
                sample.Get().LightUnit = c.LightUnit.ToPayload();
#endif

            // Read when the light starts being recorded only: its getter allocates.
            if (!has)
            {
                sample.Get().LayerShadowCullDistances = new LayerShadowCullDistances();
                sample.Get().LayerShadowCullDistances.Distances.AddRange(c.Light.layerShadowCullDistances);
            }
        }
    }
}
