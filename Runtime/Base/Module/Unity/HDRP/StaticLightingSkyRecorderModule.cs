#if HDRP_ENABLED
using Google.Protobuf.WellKnownTypes;
using PLUME.Base.Module.Unity.Common;
using PLUME.Core.Recorder;
using PLUME.Sample.Unity;
using PLUME.Sample.Unity.HDRP;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.Scripting;
using static PLUME.Core.Utils.SampleUtils;

namespace PLUME.Base.Module.Unity.HDRP
{
    [Preserve]
    public class StaticLightingSkyRecorderModule : PolledComponentRecorderModule<StaticLightingSky,
        StaticLightingSkyRecorderModule.State, StaticLightingSkyCreate, StaticLightingSkyDestroy,
        StaticLightingSkyUpdate, Empty>
    {
        public struct State
        {
            public bool Enabled;
            public VolumeProfile Profile;
            public int SkyUniqueId;
            public int CloudsUniqueId;
        }

        protected override bool PollOnlyChanged => true;

        protected override StaticLightingSkyCreate CreateCreateSample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override StaticLightingSkyDestroy CreateDestroySample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override StaticLightingSkyUpdate CreateUpdateSample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override State ReadState(StaticLightingSky sky) => new()
        {
            Enabled = sky.enabled,
            Profile = sky.profile,
            SkyUniqueId = sky.staticLightingSkyUniqueID,
            CloudsUniqueId = sky.staticLightingCloudsUniqueID
        };

        protected override void WriteChanges(bool full, ref State r, in State c, UpdateSampleBuilder sample,
            RecorderContext ctx)
        {
            if (StateDiff.Take(full, ref r.Enabled, c.Enabled))
                sample.Get().Enabled = c.Enabled;
            if (StateDiff.Take(full, ref r.Profile, c.Profile))
                sample.Get().Profile = GetAssetIdentifierPayload(c.Profile);
            if (StateDiff.Take(full, ref r.SkyUniqueId, c.SkyUniqueId))
                sample.Get().StaticLightingSkyUniqueId = c.SkyUniqueId;
            if (StateDiff.Take(full, ref r.CloudsUniqueId, c.CloudsUniqueId))
                sample.Get().StaticLightingCloudsUniqueId = c.CloudsUniqueId;
        }
    }
}
#endif
