using System.Collections.Generic;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using PLUME.Base.Module.Unity.Common;
using PLUME.Core.Object.SafeRef;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Sample.Unity;
using static PLUME.Core.Utils.SampleUtils;

namespace PLUME.Base.Module.Unity.Renderer
{
    /// <summary>
    /// Records a renderer type's creation and destruction along with the properties shared by every renderer, its own
    /// properties being recorded by a dedicated module.
    /// </summary>
    public abstract class RendererLifecycleRecorderModule<TR, TCreate, TDestroy> :
        RendererRecorderModule<TR, ComponentFrameData<TCreate, TDestroy, RendererUpdate, Empty>>
        where TR : UnityEngine.Renderer
        where TCreate : IMessage
        where TDestroy : IMessage
    {
        private readonly List<TCreate> _createSamples = new();
        private readonly List<TDestroy> _destroySamples = new();

        protected abstract TCreate CreateCreateSample(ComponentIdentifier id);

        protected abstract TDestroy CreateDestroySample(ComponentIdentifier id);

        protected override void OnObjectMarkedCreated(IComponentSafeRef<TR> objSafeRef, RecorderContext ctx)
        {
            base.OnObjectMarkedCreated(objSafeRef, ctx);
            _createSamples.Add(CreateCreateSample(GetComponentIdentifierPayload(objSafeRef)));
        }

        protected override void OnObjectMarkedDestroyed(IComponentSafeRef<TR> objSafeRef, RecorderContext ctx)
        {
            base.OnObjectMarkedDestroyed(objSafeRef, ctx);
            _destroySamples.Add(CreateDestroySample(GetComponentIdentifierPayload(objSafeRef)));
        }

        protected override ComponentFrameData<TCreate, TDestroy, RendererUpdate, Empty> CollectFrameData(
            FrameInfo frameInfo, RecorderContext ctx)
        {
            var frameData = ComponentFrameData<TCreate, TDestroy, RendererUpdate, Empty>.Pool.Get();
            frameData.AddCreateSamples(_createSamples);
            frameData.AddDestroySamples(_destroySamples);
            frameData.AddUpdateSamples(GetRendererUpdateSamples());
            return frameData;
        }

        protected override void AfterCollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            base.AfterCollectFrameData(frameInfo, ctx);
            _createSamples.Clear();
            _destroySamples.Clear();
        }
    }
}
