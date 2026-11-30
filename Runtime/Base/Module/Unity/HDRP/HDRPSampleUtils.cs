#if HDRP_ENABLED
using PLUME.Core.Utils;
using PLUME.Sample.Unity.HDRP;
using UnityEngine.Rendering.HighDefinition;
using HDDecalScaleMode = UnityEngine.Rendering.HighDefinition.DecalScaleMode;
using HDFogBlendingMode = UnityEngine.Rendering.HighDefinition.LocalVolumetricFogBlendingMode;
using HDFogMaskMode = UnityEngine.Rendering.HighDefinition.LocalVolumetricFogMaskMode;
using HDFogFalloffMode = UnityEngine.Rendering.HighDefinition.LocalVolumetricFogFalloffMode;
using HDInfluenceShape = UnityEngine.Rendering.HighDefinition.InfluenceShape;
using HDProxyShape = UnityEngine.Rendering.HighDefinition.ProxyShape;

namespace PLUME.Base.Module.Unity.HDRP
{
    public static class HDRPSampleUtils
    {
        public static HDClearColorMode ToPayload(this HDAdditionalCameraData.ClearColorMode clearColorMode)
        {
            return clearColorMode switch
            {
                HDAdditionalCameraData.ClearColorMode.Sky => HDClearColorMode.Sky,
                HDAdditionalCameraData.ClearColorMode.Color => HDClearColorMode.Color,
                HDAdditionalCameraData.ClearColorMode.None => HDClearColorMode.None,
                _ => SampleUtils.UnknownEnumValue<HDAdditionalCameraData.ClearColorMode, HDClearColorMode>(clearColorMode)
            };
        }

        public static HDCameraAntialiasingMode ToPayload(this HDAdditionalCameraData.AntialiasingMode antialiasingMode)
        {
            return antialiasingMode switch
            {
                HDAdditionalCameraData.AntialiasingMode.None => HDCameraAntialiasingMode.None,
                HDAdditionalCameraData.AntialiasingMode.FastApproximateAntialiasing => HDCameraAntialiasingMode
                    .FastApproximate,
                HDAdditionalCameraData.AntialiasingMode.TemporalAntialiasing => HDCameraAntialiasingMode.Temporal,
                HDAdditionalCameraData.AntialiasingMode.SubpixelMorphologicalAntiAliasing => HDCameraAntialiasingMode
                    .SubpixelMorphological,
                _ => SampleUtils.UnknownEnumValue<HDAdditionalCameraData.AntialiasingMode, HDCameraAntialiasingMode>(antialiasingMode)
            };
        }

        public static HDSMAAQualityLevel ToPayload(this HDAdditionalCameraData.SMAAQualityLevel smaaQualityLevel)
        {
            return smaaQualityLevel switch
            {
                HDAdditionalCameraData.SMAAQualityLevel.Low => HDSMAAQualityLevel.Low,
                HDAdditionalCameraData.SMAAQualityLevel.Medium => HDSMAAQualityLevel.Medium,
                HDAdditionalCameraData.SMAAQualityLevel.High => HDSMAAQualityLevel.High,
                _ => SampleUtils.UnknownEnumValue<HDAdditionalCameraData.SMAAQualityLevel, HDSMAAQualityLevel>(smaaQualityLevel)
            };
        }

        public static HDTAAQualityLevel ToPayload(this HDAdditionalCameraData.TAAQualityLevel taaQualityLevel)
        {
            return taaQualityLevel switch
            {
                HDAdditionalCameraData.TAAQualityLevel.Low => HDTAAQualityLevel.Low,
                HDAdditionalCameraData.TAAQualityLevel.Medium => HDTAAQualityLevel.Medium,
                HDAdditionalCameraData.TAAQualityLevel.High => HDTAAQualityLevel.High,
                _ => SampleUtils.UnknownEnumValue<HDAdditionalCameraData.TAAQualityLevel, HDTAAQualityLevel>(taaQualityLevel)
            };
        }

        public static Sample.Unity.HDRP.DecalScaleMode ToPayload(this HDDecalScaleMode scaleMode)
        {
            return scaleMode switch
            {
                HDDecalScaleMode.ScaleInvariant => Sample.Unity.HDRP.DecalScaleMode.ScaleInvariant,
                HDDecalScaleMode.InheritFromHierarchy => Sample.Unity.HDRP.DecalScaleMode.InheritFromHierarchy,
                _ => SampleUtils.UnknownEnumValue<HDDecalScaleMode, Sample.Unity.HDRP.DecalScaleMode>(scaleMode)
            };
        }

        public static Sample.Unity.HDRP.LocalVolumetricFogBlendingMode ToPayload(this HDFogBlendingMode blendingMode)
        {
            return blendingMode switch
            {
                HDFogBlendingMode.Overwrite => Sample.Unity.HDRP.LocalVolumetricFogBlendingMode.Overwrite,
                HDFogBlendingMode.Additive => Sample.Unity.HDRP.LocalVolumetricFogBlendingMode.Additive,
                HDFogBlendingMode.Multiply => Sample.Unity.HDRP.LocalVolumetricFogBlendingMode.Multiply,
                HDFogBlendingMode.Min => Sample.Unity.HDRP.LocalVolumetricFogBlendingMode.Min,
                HDFogBlendingMode.Max => Sample.Unity.HDRP.LocalVolumetricFogBlendingMode.Max,
                _ => SampleUtils.UnknownEnumValue<HDFogBlendingMode,
                    Sample.Unity.HDRP.LocalVolumetricFogBlendingMode>(blendingMode)
            };
        }

        public static Sample.Unity.HDRP.LocalVolumetricFogMaskMode ToPayload(this HDFogMaskMode maskMode)
        {
            return maskMode switch
            {
                HDFogMaskMode.Texture => Sample.Unity.HDRP.LocalVolumetricFogMaskMode.Texture,
                HDFogMaskMode.Material => Sample.Unity.HDRP.LocalVolumetricFogMaskMode.Material,
                _ => SampleUtils.UnknownEnumValue<HDFogMaskMode, Sample.Unity.HDRP.LocalVolumetricFogMaskMode>(maskMode)
            };
        }

        public static Sample.Unity.HDRP.LocalVolumetricFogFalloffMode ToPayload(this HDFogFalloffMode falloffMode)
        {
            return falloffMode switch
            {
                HDFogFalloffMode.Linear => Sample.Unity.HDRP.LocalVolumetricFogFalloffMode.Linear,
                HDFogFalloffMode.Exponential => Sample.Unity.HDRP.LocalVolumetricFogFalloffMode.Exponential,
                _ => SampleUtils.UnknownEnumValue<HDFogFalloffMode,
                    Sample.Unity.HDRP.LocalVolumetricFogFalloffMode>(falloffMode)
            };
        }

        public static ProbeMode ToPayload(this ProbeSettings.Mode mode)
        {
            return mode switch
            {
                ProbeSettings.Mode.Baked => ProbeMode.Baked,
                ProbeSettings.Mode.Realtime => ProbeMode.Realtime,
                ProbeSettings.Mode.Custom => ProbeMode.Custom,
                _ => SampleUtils.UnknownEnumValue<ProbeSettings.Mode, ProbeMode>(mode)
            };
        }

        public static Sample.Unity.HDRP.InfluenceShape ToPayload(this HDInfluenceShape shape)
        {
            return shape switch
            {
                HDInfluenceShape.Box => Sample.Unity.HDRP.InfluenceShape.Box,
                HDInfluenceShape.Sphere => Sample.Unity.HDRP.InfluenceShape.Sphere,
                _ => SampleUtils.UnknownEnumValue<HDInfluenceShape, Sample.Unity.HDRP.InfluenceShape>(shape)
            };
        }

        public static Sample.Unity.HDRP.ProxyShape ToPayload(this HDProxyShape shape)
        {
            return shape switch
            {
                HDProxyShape.Box => Sample.Unity.HDRP.ProxyShape.Box,
                HDProxyShape.Sphere => Sample.Unity.HDRP.ProxyShape.Sphere,
                HDProxyShape.Infinite => Sample.Unity.HDRP.ProxyShape.Infinite,
                _ => SampleUtils.UnknownEnumValue<HDProxyShape, Sample.Unity.HDRP.ProxyShape>(shape)
            };
        }
    }
}
#endif
