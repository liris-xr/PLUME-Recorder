using Google.Protobuf.WellKnownTypes;
using PLUME.Base.Module.Unity.Common;
using PLUME.Core.Recorder;
using PLUME.Sample.Unity;
using UnityEngine;
using UnityEngine.Scripting;
using static PLUME.Core.Utils.SampleUtils;

namespace PLUME.Base.Module.Unity.Terrain
{
    [Preserve]
    public class TerrainRecorderModule : PolledComponentRecorderModule<UnityEngine.Terrain, TerrainRecorderModule.State,
        TerrainCreate, TerrainDestroy, TerrainUpdate, Empty>
    {
        public struct State
        {
            public bool Enabled;
            public TerrainData TerrainData;
            public float TreeDistance;
            public float TreeBillboardDistance;
            public float TreeCrossFadeLength;
            public int TreeMaximumFullLodCount;
            public float DetailObjectDistance;
            public float DetailObjectDensity;
            public float HeightmapPixelError;
            public int HeightmapMaximumLod;
            public float BasemapDistance;
            public int LightmapIndex;
            public int RealtimeLightmapIndex;
            public Vector4 LightmapScaleOffset;
            public Vector4 RealtimeLightmapScaleOffset;
            public bool KeepUnusedRenderingResources;
            public UnityEngine.Rendering.ShadowCastingMode ShadowCastingMode;
            public UnityEngine.Rendering.ReflectionProbeUsage ReflectionProbeUsage;
            public Material MaterialTemplate;
            public bool DrawHeightmap;
            public bool AllowAutoConnect;
            public int GroupingId;
            public bool DrawInstanced;
            public Texture NormalmapTexture;
            public bool DrawTreesAndFoliage;
            public Vector3 PatchBoundsMultiplier;
            public float TreeLodBiasMultiplier;
            public bool CollectDetailPatches;
        }

        protected override bool PollOnlyChanged => true;

        protected override TerrainCreate CreateCreateSample(ComponentIdentifier id) => new() { Component = id };

        protected override TerrainDestroy CreateDestroySample(ComponentIdentifier id) => new() { Component = id };

        protected override TerrainUpdate CreateUpdateSample(ComponentIdentifier id) => new() { Component = id };

        protected override State ReadState(UnityEngine.Terrain terrain) => new()
        {
            Enabled = terrain.enabled,
            TerrainData = terrain.terrainData,
            TreeDistance = terrain.treeDistance,
            TreeBillboardDistance = terrain.treeBillboardDistance,
            TreeCrossFadeLength = terrain.treeCrossFadeLength,
            TreeMaximumFullLodCount = terrain.treeMaximumFullLODCount,
            DetailObjectDistance = terrain.detailObjectDistance,
            DetailObjectDensity = terrain.detailObjectDensity,
            HeightmapPixelError = terrain.heightmapPixelError,
            HeightmapMaximumLod = terrain.heightmapMaximumLOD,
            BasemapDistance = terrain.basemapDistance,
            LightmapIndex = terrain.lightmapIndex,
            RealtimeLightmapIndex = terrain.realtimeLightmapIndex,
            LightmapScaleOffset = terrain.lightmapScaleOffset,
            RealtimeLightmapScaleOffset = terrain.realtimeLightmapScaleOffset,
            KeepUnusedRenderingResources = terrain.keepUnusedRenderingResources,
            ShadowCastingMode = terrain.shadowCastingMode,
            ReflectionProbeUsage = terrain.reflectionProbeUsage,
            MaterialTemplate = terrain.materialTemplate,
            DrawHeightmap = terrain.drawHeightmap,
            AllowAutoConnect = terrain.allowAutoConnect,
            GroupingId = terrain.groupingID,
            DrawInstanced = terrain.drawInstanced,
            NormalmapTexture = terrain.normalmapTexture,
            DrawTreesAndFoliage = terrain.drawTreesAndFoliage,
            PatchBoundsMultiplier = terrain.patchBoundsMultiplier,
            TreeLodBiasMultiplier = terrain.treeLODBiasMultiplier,
            CollectDetailPatches = terrain.collectDetailPatches
        };

        protected override void WriteChanges(bool full, ref State r, in State c, UpdateSampleBuilder sample,
            RecorderContext ctx)
        {
            if (StateDiff.Take(full, ref r.Enabled, c.Enabled))
                sample.Get().Enabled = c.Enabled;
            if (StateDiff.Take(full, ref r.TerrainData, c.TerrainData))
                sample.Get().TerrainData = ctx.GetAssetIdentifierPayload(c.TerrainData);
            if (StateDiff.Take(full, ref r.TreeDistance, c.TreeDistance))
                sample.Get().TreeDistance = c.TreeDistance;
            if (StateDiff.Take(full, ref r.TreeBillboardDistance, c.TreeBillboardDistance))
                sample.Get().TreeBillboardDistance = c.TreeBillboardDistance;
            if (StateDiff.Take(full, ref r.TreeCrossFadeLength, c.TreeCrossFadeLength))
                sample.Get().TreeCrossFadeLength = c.TreeCrossFadeLength;
            if (StateDiff.Take(full, ref r.TreeMaximumFullLodCount, c.TreeMaximumFullLodCount))
                sample.Get().TreeMaximumFullLodCount = c.TreeMaximumFullLodCount;
            if (StateDiff.Take(full, ref r.DetailObjectDistance, c.DetailObjectDistance))
                sample.Get().DetailObjectDistance = c.DetailObjectDistance;
            if (StateDiff.Take(full, ref r.DetailObjectDensity, c.DetailObjectDensity))
                sample.Get().DetailObjectDensity = c.DetailObjectDensity;
            if (StateDiff.Take(full, ref r.HeightmapPixelError, c.HeightmapPixelError))
                sample.Get().HeightmapPixelError = c.HeightmapPixelError;
            if (StateDiff.Take(full, ref r.HeightmapMaximumLod, c.HeightmapMaximumLod))
                sample.Get().HeightmapMaximumLod = c.HeightmapMaximumLod;
            if (StateDiff.Take(full, ref r.BasemapDistance, c.BasemapDistance))
                sample.Get().BasemapDistance = c.BasemapDistance;
            if (StateDiff.Take(full, ref r.LightmapIndex, c.LightmapIndex))
                sample.Get().LightmapIndex = c.LightmapIndex;
            if (StateDiff.Take(full, ref r.RealtimeLightmapIndex, c.RealtimeLightmapIndex))
                sample.Get().RealtimeLightmapIndex = c.RealtimeLightmapIndex;
            if (StateDiff.Take(full, ref r.LightmapScaleOffset, c.LightmapScaleOffset))
                sample.Get().LightmapScaleOffset = c.LightmapScaleOffset.ToPayload();
            if (StateDiff.Take(full, ref r.RealtimeLightmapScaleOffset, c.RealtimeLightmapScaleOffset))
                sample.Get().RealtimeLightmapScaleOffset = c.RealtimeLightmapScaleOffset.ToPayload();
            if (StateDiff.Take(full, ref r.KeepUnusedRenderingResources, c.KeepUnusedRenderingResources))
                sample.Get().KeepUnusedRenderingResources = c.KeepUnusedRenderingResources;
            if (StateDiff.Take(full, ref r.ShadowCastingMode, c.ShadowCastingMode))
                sample.Get().ShadowCastingMode = c.ShadowCastingMode.ToPayload();
            if (StateDiff.Take(full, ref r.ReflectionProbeUsage, c.ReflectionProbeUsage))
                sample.Get().ReflectionProbeUsage = c.ReflectionProbeUsage.ToPayload();
            if (StateDiff.Take(full, ref r.MaterialTemplate, c.MaterialTemplate))
                sample.Get().MaterialTemplate = ctx.GetAssetIdentifierPayload(c.MaterialTemplate);
            if (StateDiff.Take(full, ref r.DrawHeightmap, c.DrawHeightmap))
                sample.Get().DrawHeightmap = c.DrawHeightmap;
            if (StateDiff.Take(full, ref r.AllowAutoConnect, c.AllowAutoConnect))
                sample.Get().AllowAutoConnect = c.AllowAutoConnect;
            if (StateDiff.Take(full, ref r.GroupingId, c.GroupingId))
                sample.Get().GroupingId = c.GroupingId;
            if (StateDiff.Take(full, ref r.DrawInstanced, c.DrawInstanced))
                sample.Get().DrawInstanced = c.DrawInstanced;
            if (StateDiff.Take(full, ref r.NormalmapTexture, c.NormalmapTexture))
                sample.Get().NormalmapTexture = ctx.GetAssetIdentifierPayload(c.NormalmapTexture);
            if (StateDiff.Take(full, ref r.DrawTreesAndFoliage, c.DrawTreesAndFoliage))
                sample.Get().DrawTreesAndFoliage = c.DrawTreesAndFoliage;
            if (StateDiff.Take(full, ref r.PatchBoundsMultiplier, c.PatchBoundsMultiplier))
                sample.Get().PatchBoundsMultiplier = c.PatchBoundsMultiplier.ToPayload();
            if (StateDiff.Take(full, ref r.TreeLodBiasMultiplier, c.TreeLodBiasMultiplier))
                sample.Get().TreeLodBiasMultiplier = c.TreeLodBiasMultiplier;
            if (StateDiff.Take(full, ref r.CollectDetailPatches, c.CollectDetailPatches))
                sample.Get().CollectDetailPatches = c.CollectDetailPatches;
        }
    }
}
