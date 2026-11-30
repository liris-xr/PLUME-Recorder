#if CORE_RP_ENABLED
using System.Linq;
using PLUME.Base.Module.Unity.Common;
using PLUME.Sample.Unity;
using PLUME.Sample.Unity.URP;
using UnityEngine.Rendering;
using UnityEngine.Scripting;
using static PLUME.Core.Utils.SampleUtils;

namespace PLUME.Base.Module.Unity.Volume
{
    [Preserve]
    public class VolumeRecorderModule : PolledComponentRecorderModule<UnityEngine.Rendering.Volume,
        VolumeRecorderModule.State, VolumeCreate, VolumeDestroy, VolumeUpdate, VolumeUpdateEnabled>
    {
        public struct State
        {
            public UnityEngine.Rendering.Volume Volume;
            public bool Enabled;
            public bool IsGlobal;
            public float BlendDistance;
            public float Weight;
            public float Priority;
            public VolumeProfile SharedProfile;
        }

        protected override bool PollOnlyChanged => true;

        protected override VolumeCreate CreateCreateSample(ComponentIdentifier id) => new() { Component = id };

        protected override VolumeDestroy CreateDestroySample(ComponentIdentifier id) => new() { Component = id };

        protected override VolumeUpdate CreateUpdateSample(ComponentIdentifier id) => new() { Component = id };

        protected override State ReadState(UnityEngine.Rendering.Volume volume) => new()
        {
            Volume = volume,
            Enabled = volume.enabled,
            IsGlobal = volume.isGlobal,
            BlendDistance = volume.blendDistance,
            Weight = volume.weight,
            Priority = volume.priority,
            SharedProfile = volume.sharedProfile
        };

        protected override void WriteChanges(bool full, ref State r, in State c, UpdateSampleBuilder sample)
        {
            if (full)
            {
                sample.Get().Colliders = new VolumeUpdate.Types.Colliders();
                sample.Get().Colliders.Ids.AddRange(c.Volume.colliders.Select(GetComponentIdentifierPayload));
            }

            if (StateDiff.Take(full, ref r.IsGlobal, c.IsGlobal))
                sample.Get().IsGlobal = c.IsGlobal;
            if (StateDiff.Take(full, ref r.BlendDistance, c.BlendDistance))
                sample.Get().BlendDistance = c.BlendDistance;
            if (StateDiff.Take(full, ref r.Weight, c.Weight))
                sample.Get().Weight = c.Weight;
            if (StateDiff.Take(full, ref r.Priority, c.Priority))
                sample.Get().Priority = c.Priority;
            if (StateDiff.Take(full, ref r.SharedProfile, c.SharedProfile))
                sample.Get().SharedProfile = GetAssetIdentifierPayload(c.SharedProfile);

            if (StateDiff.Take(full, ref r.Enabled, c.Enabled))
                AddEventSample(new VolumeUpdateEnabled
                    { Component = GetComponentIdentifierPayload(c.Volume), Enabled = c.Enabled });
        }
    }
}
#endif
