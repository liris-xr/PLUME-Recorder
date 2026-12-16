#if HDRP_ENABLED
using Google.Protobuf.WellKnownTypes;
using PLUME.Base.Module.Unity.Common;
using PLUME.Core.Recorder;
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

        protected override void WriteChanges(bool full, ref State recorded, in State current,
            UpdateSampleBuilder sample, RecorderContext ctx)
        {
            ref var r = ref recorded.Parameters;
            var c = current.Parameters;

            if (StateDiff.Take(full, ref recorded.Enabled, current.Enabled))
                sample.Get().Enabled = current.Enabled;
            if (StateDiff.Take(full, ref r.albedo, c.albedo))
                sample.Get().Albedo = c.albedo.ToPayload();
            if (StateDiff.Take(full, ref r.meanFreePath, c.meanFreePath))
                sample.Get().MeanFreePath = c.meanFreePath;
            if (StateDiff.Take(full, ref r.blendingMode, c.blendingMode))
                sample.Get().BlendingMode = c.blendingMode.ToPayload();
            if (StateDiff.Take(full, ref r.priority, c.priority))
                sample.Get().Priority = c.priority;
            if (StateDiff.Take(full, ref r.size, c.size))
                sample.Get().Size = c.size.ToPayload();
            if (StateDiff.Take(full, ref r.volumeMask, c.volumeMask))
                sample.Get().VolumeMask = ctx.GetAssetIdentifierPayload(c.volumeMask);
            if (StateDiff.Take(full, ref r.materialMask, c.materialMask))
                sample.Get().MaterialMask = ctx.GetAssetIdentifierPayload(c.materialMask);
            if (StateDiff.Take(full, ref r.maskMode, c.maskMode))
                sample.Get().MaskMode = c.maskMode.ToPayload();
            if (StateDiff.Take(full, ref r.textureScrollingSpeed, c.textureScrollingSpeed))
                sample.Get().TextureScrollingSpeed = c.textureScrollingSpeed.ToPayload();
            if (StateDiff.Take(full, ref r.textureTiling, c.textureTiling))
                sample.Get().TextureTiling = c.textureTiling.ToPayload();
            if (StateDiff.Take(full, ref r.textureOffset, c.textureOffset))
                sample.Get().TextureOffset = c.textureOffset.ToPayload();
            if (StateDiff.Take(full, ref r.positiveFade, c.positiveFade))
                sample.Get().PositiveFade = c.positiveFade.ToPayload();
            if (StateDiff.Take(full, ref r.negativeFade, c.negativeFade))
                sample.Get().NegativeFade = c.negativeFade.ToPayload();
            if (StateDiff.Take(full, ref r.invertFade, c.invertFade))
                sample.Get().InvertFade = c.invertFade;
            if (StateDiff.Take(full, ref r.distanceFadeStart, c.distanceFadeStart))
                sample.Get().DistanceFadeStart = c.distanceFadeStart;
            if (StateDiff.Take(full, ref r.distanceFadeEnd, c.distanceFadeEnd))
                sample.Get().DistanceFadeEnd = c.distanceFadeEnd;
            if (StateDiff.Take(full, ref r.falloffMode, c.falloffMode))
                sample.Get().FalloffMode = c.falloffMode.ToPayload();
        }
    }
}
#endif
