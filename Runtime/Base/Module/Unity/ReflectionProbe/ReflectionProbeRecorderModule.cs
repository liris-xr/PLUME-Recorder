using Google.Protobuf.WellKnownTypes;
using PLUME.Base.Module.Unity.Common;
using PLUME.Core.Recorder;
using PLUME.Sample.Unity;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Scripting;
using static PLUME.Core.Utils.SampleUtils;

namespace PLUME.Base.Module.Unity.ReflectionProbe
{
    [Preserve]
    public class ReflectionProbeRecorderModule : PolledComponentRecorderModule<UnityEngine.ReflectionProbe,
        ReflectionProbeRecorderModule.State, ReflectionProbeCreate, ReflectionProbeDestroy, ReflectionProbeUpdate,
        Empty>
    {
        public struct State
        {
            public bool Enabled;
            public UnityEngine.Rendering.ReflectionProbeMode Mode;
            public UnityEngine.Rendering.ReflectionProbeRefreshMode RefreshMode;
            public UnityEngine.Rendering.ReflectionProbeTimeSlicingMode TimeSlicingMode;
            public UnityEngine.Rendering.ReflectionProbeClearFlags ClearFlags;
            public int Importance;
            public float Intensity;
            public float NearClipPlane;
            public float FarClipPlane;
            public bool RenderDynamicObjects;
            public bool BoxProjection;
            public float BlendDistance;
            public Vector3 Center;
            public Vector3 Size;
            public int Resolution;
            public bool Hdr;
            public float ShadowDistance;
            public Color BackgroundColor;
            public int CullingMask;
            public Texture CustomBakedTexture;
            public Texture BakedTexture;
        }

        protected override bool PollOnlyChanged => true;

        protected override ReflectionProbeCreate CreateCreateSample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override ReflectionProbeDestroy CreateDestroySample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override ReflectionProbeUpdate CreateUpdateSample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override State ReadState(UnityEngine.ReflectionProbe probe) => new()
        {
            Enabled = probe.enabled,
            Mode = probe.mode,
            RefreshMode = probe.refreshMode,
            TimeSlicingMode = probe.timeSlicingMode,
            ClearFlags = probe.clearFlags,
            Importance = probe.importance,
            Intensity = probe.intensity,
            NearClipPlane = probe.nearClipPlane,
            FarClipPlane = probe.farClipPlane,
            RenderDynamicObjects = probe.renderDynamicObjects,
            BoxProjection = probe.boxProjection,
            BlendDistance = probe.blendDistance,
            Center = probe.center,
            Size = probe.size,
            Resolution = probe.resolution,
            Hdr = probe.hdr,
            ShadowDistance = probe.shadowDistance,
            BackgroundColor = probe.backgroundColor,
            CullingMask = probe.cullingMask,
            CustomBakedTexture = probe.customBakedTexture,
            BakedTexture = probe.bakedTexture
        };

        protected override void WriteChanges(bool full, ref State r, in State c, UpdateSampleBuilder sample,
            RecorderContext ctx)
        {
            if (StateDiff.Take(full, ref r.Enabled, c.Enabled))
                sample.Get().Enabled = c.Enabled;
            if (StateDiff.Take(full, ref r.Mode, c.Mode))
                sample.Get().Mode = c.Mode.ToPayload();
            if (StateDiff.Take(full, ref r.RefreshMode, c.RefreshMode))
                sample.Get().RefreshMode = c.RefreshMode.ToPayload();
            if (StateDiff.Take(full, ref r.TimeSlicingMode, c.TimeSlicingMode))
                sample.Get().TimeSlicingMode = c.TimeSlicingMode.ToPayload();
            if (StateDiff.Take(full, ref r.ClearFlags, c.ClearFlags))
                sample.Get().ClearFlags = c.ClearFlags.ToPayload();
            if (StateDiff.Take(full, ref r.Importance, c.Importance))
                sample.Get().Importance = c.Importance;
            if (StateDiff.Take(full, ref r.Intensity, c.Intensity))
                sample.Get().Intensity = c.Intensity;
            if (StateDiff.Take(full, ref r.NearClipPlane, c.NearClipPlane))
                sample.Get().NearClipPlane = c.NearClipPlane;
            if (StateDiff.Take(full, ref r.FarClipPlane, c.FarClipPlane))
                sample.Get().FarClipPlane = c.FarClipPlane;
            if (StateDiff.Take(full, ref r.RenderDynamicObjects, c.RenderDynamicObjects))
                sample.Get().RenderDynamicObjects = c.RenderDynamicObjects;
            if (StateDiff.Take(full, ref r.BoxProjection, c.BoxProjection))
                sample.Get().BoxProjection = c.BoxProjection;
            if (StateDiff.Take(full, ref r.BlendDistance, c.BlendDistance))
                sample.Get().BlendDistance = c.BlendDistance;
            if (StateDiff.Take(full, ref r.Center, c.Center) || StateDiff.Take(full, ref r.Size, c.Size))
                sample.Get().Bounds = new Bounds(c.Center, c.Size).ToPayload();
            if (StateDiff.Take(full, ref r.Resolution, c.Resolution))
                sample.Get().Resolution = c.Resolution;
            if (StateDiff.Take(full, ref r.Hdr, c.Hdr))
                sample.Get().Hdr = c.Hdr;
            if (StateDiff.Take(full, ref r.ShadowDistance, c.ShadowDistance))
                sample.Get().ShadowDistance = c.ShadowDistance;
            if (StateDiff.Take(full, ref r.BackgroundColor, c.BackgroundColor))
                sample.Get().BackgroundColor = c.BackgroundColor.ToPayload();
            if (StateDiff.Take(full, ref r.CullingMask, c.CullingMask))
                sample.Get().CullingMask = c.CullingMask;
            if (StateDiff.Take(full, ref r.CustomBakedTexture, c.CustomBakedTexture))
                sample.Get().CustomBakedTexture = ctx.GetAssetIdentifierPayload(c.CustomBakedTexture);
            if (StateDiff.Take(full, ref r.BakedTexture, c.BakedTexture))
                sample.Get().BakedTexture = ctx.GetAssetIdentifierPayload(c.BakedTexture);
        }
    }
}
