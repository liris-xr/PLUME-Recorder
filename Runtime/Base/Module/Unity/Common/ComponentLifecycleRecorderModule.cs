using System.Collections.Generic;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using PLUME.Core.Object.SafeRef;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Sample.Unity;
using UnityEngine;
using static PLUME.Core.Utils.SampleUtils;

namespace PLUME.Base.Module.Unity.Common
{
    /// <summary>
    /// Records only the creation and destruction of a component type, its properties being recorded by other modules
    /// (e.g. the properties shared by every renderer).
    /// </summary>
    public abstract class ComponentLifecycleRecorderModule<TC, TCreate, TDestroy> :
        ComponentRecorderModule<TC, ComponentFrameData<TCreate, TDestroy, Empty, Empty>>
        where TC : Component
        where TCreate : IMessage
        where TDestroy : IMessage
    {
        private readonly FrameSamples<IComponentSafeRef<TC>, TCreate, TDestroy, Empty, Empty> _samples =
            new(_ => new Empty());

        protected abstract TCreate CreateCreateSample(ComponentIdentifier id);

        protected abstract TDestroy CreateDestroySample(ComponentIdentifier id);

        protected override void OnObjectMarkedCreated(IComponentSafeRef<TC> objSafeRef, RecorderContext ctx)
        {
            base.OnObjectMarkedCreated(objSafeRef, ctx);
            _samples.Create(objSafeRef, CreateCreateSample(GetComponentIdentifierPayload(objSafeRef)));
        }

        protected override void OnObjectMarkedDestroyed(IComponentSafeRef<TC> objSafeRef, RecorderContext ctx)
        {
            base.OnObjectMarkedDestroyed(objSafeRef, ctx);
            _samples.Destroy(objSafeRef, CreateDestroySample(GetComponentIdentifierPayload(objSafeRef)));
        }

        protected override void OnStopRecording(RecorderContext ctx)
        {
            base.OnStopRecording(ctx);
            _samples.Clear();
        }

        protected override ComponentFrameData<TCreate, TDestroy, Empty, Empty> CollectFrameData(FrameInfo frameInfo,
            RecorderContext ctx)
        {
            var frameData = ComponentFrameData<TCreate, TDestroy, Empty, Empty>.Pool.Get();
            _samples.CopyTo(frameData);
            return frameData;
        }

        protected override void AfterCollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            base.AfterCollectFrameData(frameInfo, ctx);
            _samples.Clear();
        }
    }
}
