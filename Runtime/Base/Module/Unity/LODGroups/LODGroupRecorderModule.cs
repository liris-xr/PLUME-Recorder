using Google.Protobuf.WellKnownTypes;
using PLUME.Base.Hooks;
using PLUME.Base.Module.Unity.Common;
using PLUME.Core.Recorder;
using PLUME.Sample.Unity;
using UnityEngine.Scripting;
using static PLUME.Core.Utils.SampleUtils;
using LOD = PLUME.Sample.Unity.LOD;

namespace PLUME.Base.Module.Unity.LODGroups
{
    /// <summary>
    /// Records LOD groups, so that a player selects the LOD for its own camera instead of drawing every level. The
    /// LODs are only read when they change: <see cref="UnityEngine.LODGroup.GetLODs"/> allocates.
    /// </summary>
    [Preserve]
    public class LODGroupRecorderModule : PolledComponentRecorderModule<UnityEngine.LODGroup,
        LODGroupRecorderModule.State, LODGroupCreate, LODGroupDestroy, LODGroupUpdate, Empty>
    {
        public struct State
        {
            public UnityEngine.LODGroup Group;
            public bool Enabled;
            public float Size;
            public UnityEngine.Vector3 LocalReferencePoint;
            public UnityEngine.LODFadeMode FadeMode;
            public bool AnimateCrossFading;
            public int LodCount;
        }

        protected override bool PollOnlyChanged => true;

        protected override void OnCreate(RecorderContext ctx)
        {
            base.OnCreate(ctx);
            Subscribe<LODGroupHooks.OnLODsChangedDelegate>(
                h => LODGroupHooks.OnLODsChanged += h, h => LODGroupHooks.OnLODsChanged -= h,
                group => OnLODsChanged(group, ctx));
        }

        private void OnLODsChanged(UnityEngine.LODGroup group, RecorderContext ctx)
        {
            if (ctx.IsRecordingWith(this))
                InvalidateState(ctx.SafeRefProvider.GetOrCreateComponentSafeRef(group));
        }

        protected override LODGroupCreate CreateCreateSample(ComponentIdentifier id) => new() { Component = id };

        protected override LODGroupDestroy CreateDestroySample(ComponentIdentifier id) => new() { Component = id };

        protected override LODGroupUpdate CreateUpdateSample(ComponentIdentifier id) => new() { Component = id };

        protected override State ReadState(UnityEngine.LODGroup group) => new()
        {
            Group = group,
            Enabled = group.enabled,
            Size = group.size,
            LocalReferencePoint = group.localReferencePoint,
            FadeMode = group.fadeMode,
            AnimateCrossFading = group.animateCrossFading,
            LodCount = group.lodCount
        };

        protected override void WriteChanges(bool full, ref State r, in State c, UpdateSampleBuilder sample,
            RecorderContext ctx)
        {
            if (StateDiff.Take(full, ref r.Enabled, c.Enabled))
                sample.Get().Enabled = c.Enabled;
            if (StateDiff.Take(full, ref r.Size, c.Size))
                sample.Get().Size = c.Size;
            if (StateDiff.Take(full, ref r.LocalReferencePoint, c.LocalReferencePoint))
                sample.Get().LocalReferencePoint = c.LocalReferencePoint.ToPayload();
            if (StateDiff.Take(full, ref r.FadeMode, c.FadeMode))
                sample.Get().FadeMode = c.FadeMode.ToPayload();
            if (StateDiff.Take(full, ref r.AnimateCrossFading, c.AnimateCrossFading))
                sample.Get().AnimateCrossFading = c.AnimateCrossFading;
            if (StateDiff.Take(full, ref r.LodCount, c.LodCount))
                sample.Get().Lods = ReadLods(c.Group, ctx);
        }

        private static LODGroupUpdate.Types.LODs ReadLods(UnityEngine.LODGroup group, RecorderContext ctx)
        {
            var lods = new LODGroupUpdate.Types.LODs();

            foreach (var lod in group.GetLODs())
            {
                var lodPayload = new LOD
                {
                    ScreenRelativeTransitionHeight = lod.screenRelativeTransitionHeight,
                    FadeTransitionWidth = lod.fadeTransitionWidth
                };

                foreach (var renderer in lod.renderers)
                    lodPayload.Renderers.Add(ctx.GetComponentIdentifierPayload(renderer));

                lods.Lods.Add(lodPayload);
            }

            return lods;
        }
    }
}
