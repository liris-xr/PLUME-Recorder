#if HDRP_ENABLED
using Google.Protobuf.WellKnownTypes;
using PLUME.Base.Module.Unity.Common;
using PLUME.Core.Recorder;
using PLUME.Sample.Unity;
using PLUME.Sample.Unity.HDRP;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.Scripting;
using static PLUME.Core.Utils.SampleUtils;

namespace PLUME.Base.Module.Unity.HDRP
{
    [Preserve]
    public class ReflectionProxyVolumeRecorderModule : PolledComponentRecorderModule<ReflectionProxyVolumeComponent,
        ReflectionProxyVolumeRecorderModule.State, ReflectionProxyVolumeCreate, ReflectionProxyVolumeDestroy,
        ReflectionProxyVolumeUpdate, Empty>
    {
        public struct State
        {
            public bool Enabled;
            public UnityEngine.Rendering.HighDefinition.ProxyShape Shape;
            public Vector3 BoxSize;
            public float SphereRadius;
        }

        protected override bool PollOnlyChanged => true;

        protected override ReflectionProxyVolumeCreate CreateCreateSample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override ReflectionProxyVolumeDestroy CreateDestroySample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override ReflectionProxyVolumeUpdate CreateUpdateSample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override State ReadState(ReflectionProxyVolumeComponent component)
        {
            var proxy = component.proxyVolume;
            return new State
            {
                Enabled = component.enabled,
                Shape = proxy.shape,
                BoxSize = proxy.boxSize,
                SphereRadius = proxy.sphereRadius
            };
        }

        protected override void WriteChanges(bool full, ref State r, in State c, UpdateSampleBuilder sample,
            RecorderContext ctx)
        {
            if (StateDiff.Take(full, ref r.Enabled, c.Enabled))
                sample.Get().Enabled = c.Enabled;
            if (StateDiff.Take(full, ref r.Shape, c.Shape))
                sample.Get().Shape = c.Shape.ToPayload();
            if (StateDiff.Take(full, ref r.BoxSize, c.BoxSize))
                sample.Get().BoxSize = c.BoxSize.ToPayload();
            if (StateDiff.Take(full, ref r.SphereRadius, c.SphereRadius))
                sample.Get().SphereRadius = c.SphereRadius;
        }
    }
}
#endif
