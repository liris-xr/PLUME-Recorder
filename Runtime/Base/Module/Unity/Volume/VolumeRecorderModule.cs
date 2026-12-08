#if CORE_RP_ENABLED
using PLUME.Core.Recorder;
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
        VolumeRecorderModule.State, VolumeCreate, VolumeDestroy, VolumeUpdate, Google.Protobuf.WellKnownTypes.Empty>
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
            public VolumeProfile Profile;
            public int CollidersHash;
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
            SharedProfile = volume.sharedProfile,
            // Not the profile getter alone: it instantiates the profile.
            Profile = volume.HasInstantiatedProfile() ? volume.profile : null,
            CollidersHash = GetCollidersHash(volume)
        };

        // The colliders are gathered when the volume is enabled.
        private static int GetCollidersHash(UnityEngine.Rendering.Volume volume)
        {
            var hash = volume.colliders.Count;
            foreach (var collider in volume.colliders)
                hash = hash * 31 + (collider is null ? 0 : collider.GetInstanceID());
            return hash;
        }

        protected override void WriteChanges(bool full, ref State r, in State c, UpdateSampleBuilder sample,
            RecorderContext ctx)
        {
            if (StateDiff.Take(full, ref r.CollidersHash, c.CollidersHash))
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
            if (StateDiff.Take(full, ref r.Profile, c.Profile))
                sample.Get().Profile = GetAssetIdentifierPayload(c.Profile);

            if (StateDiff.Take(full, ref r.Enabled, c.Enabled))
                sample.Get().Enabled = c.Enabled;
        }
    }
}
#endif
