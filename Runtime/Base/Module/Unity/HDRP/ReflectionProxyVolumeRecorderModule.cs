#if HDRP_ENABLED
using Google.Protobuf.WellKnownTypes;
using PLUME.Base.Module.Unity.Common;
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
            return new State { Shape = proxy.shape, BoxSize = proxy.boxSize, SphereRadius = proxy.sphereRadius };
        }

        protected override void WriteChanges(bool has, in State p, in State c, UpdateSampleBuilder sample)
        {
            if (StateDiff.Changed(has, (int)p.Shape, (int)c.Shape))
                sample.Get().Shape = c.Shape.ToPayload();
            if (StateDiff.Changed(has, p.BoxSize, c.BoxSize))
                sample.Get().BoxSize = c.BoxSize.ToPayload();
            if (StateDiff.Changed(has, p.SphereRadius, c.SphereRadius))
                sample.Get().SphereRadius = c.SphereRadius;
        }
    }
}
#endif
