#if HDRP_ENABLED
using Google.Protobuf.WellKnownTypes;
using PLUME.Base.Module.Unity.Common;
using PLUME.Sample.Unity;
using PLUME.Sample.Unity.HDRP;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.Scripting;
using static PLUME.Core.Utils.SampleUtils;
using LocalVolumetricFog = UnityEngine.Rendering.HighDefinition.LocalVolumetricFog;

namespace PLUME.Base.Module.Unity.HDRP
{
    [Preserve]
    public class LocalVolumetricFogRecorderModule : PolledComponentRecorderModule<LocalVolumetricFog,
        LocalVolumetricFogRecorderModule.State, LocalVolumetricFogCreate, LocalVolumetricFogDestroy,
        LocalVolumetricFogUpdate, Empty>
    {
        public struct State
        {
            public bool Enabled;
            public LocalVolumetricFogArtistParameters Parameters;
        }

        protected override bool PollOnlyChanged => true;

        protected override LocalVolumetricFogCreate CreateCreateSample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override LocalVolumetricFogDestroy CreateDestroySample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override LocalVolumetricFogUpdate CreateUpdateSample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override State ReadState(LocalVolumetricFog fog) =>
            new() { Enabled = fog.enabled, Parameters = fog.parameters };

        protected override void WriteChanges(bool has, in State previous, in State current,
            UpdateSampleBuilder sample)
        {
            var p = previous.Parameters;
            var c = current.Parameters;

            if (StateDiff.Changed(has, previous.Enabled, current.Enabled))
                sample.Get().Enabled = current.Enabled;
            if (StateDiff.Changed(has, p.albedo, c.albedo))
                sample.Get().Albedo = c.albedo.ToPayload();
            if (StateDiff.Changed(has, p.meanFreePath, c.meanFreePath))
                sample.Get().MeanFreePath = c.meanFreePath;
            if (StateDiff.Changed(has, (int)p.blendingMode, (int)c.blendingMode))
                sample.Get().BlendingMode = c.blendingMode.ToPayload();
            if (StateDiff.Changed(has, p.priority, c.priority))
                sample.Get().Priority = c.priority;
            if (StateDiff.Changed(has, p.size, c.size))
                sample.Get().Size = c.size.ToPayload();
            if (StateDiff.Changed(has, p.volumeMask, c.volumeMask))
                sample.Get().VolumeMask = GetAssetIdentifierPayload(c.volumeMask);
            if (StateDiff.Changed(has, p.materialMask, c.materialMask))
                sample.Get().MaterialMask = GetAssetIdentifierPayload(c.materialMask);
            if (StateDiff.Changed(has, (int)p.maskMode, (int)c.maskMode))
                sample.Get().MaskMode = c.maskMode.ToPayload();
            if (StateDiff.Changed(has, p.textureScrollingSpeed, c.textureScrollingSpeed))
                sample.Get().TextureScrollingSpeed = c.textureScrollingSpeed.ToPayload();
            if (StateDiff.Changed(has, p.textureTiling, c.textureTiling))
                sample.Get().TextureTiling = c.textureTiling.ToPayload();
            if (StateDiff.Changed(has, p.textureOffset, c.textureOffset))
                sample.Get().TextureOffset = c.textureOffset.ToPayload();
            if (StateDiff.Changed(has, p.positiveFade, c.positiveFade))
                sample.Get().PositiveFade = c.positiveFade.ToPayload();
            if (StateDiff.Changed(has, p.negativeFade, c.negativeFade))
                sample.Get().NegativeFade = c.negativeFade.ToPayload();
            if (StateDiff.Changed(has, p.invertFade, c.invertFade))
                sample.Get().InvertFade = c.invertFade;
            if (StateDiff.Changed(has, p.distanceFadeStart, c.distanceFadeStart))
                sample.Get().DistanceFadeStart = c.distanceFadeStart;
            if (StateDiff.Changed(has, p.distanceFadeEnd, c.distanceFadeEnd))
                sample.Get().DistanceFadeEnd = c.distanceFadeEnd;
            if (StateDiff.Changed(has, (int)p.falloffMode, (int)c.falloffMode))
                sample.Get().FalloffMode = c.falloffMode.ToPayload();
        }
    }
}
#endif
