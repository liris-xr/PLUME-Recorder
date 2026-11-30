using PLUME.Base.Module.Unity.Common;
using Google.Protobuf.WellKnownTypes;
using System.Collections.Generic;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Sample.Unity.UI;
using UnityEngine.Scripting;
using ContentSizeFitterSafeRef = PLUME.Core.Object.SafeRef.IComponentSafeRef<UnityEngine.UI.ContentSizeFitter>;
using static PLUME.Core.Utils.SampleUtils;
using ContentSizeFitterFrameData = PLUME.Base.Module.Unity.Common.ComponentFrameData<
    PLUME.Sample.Unity.UI.ContentSizeFitterCreate,
    PLUME.Sample.Unity.UI.ContentSizeFitterDestroy,
    PLUME.Sample.Unity.UI.ContentSizeFitterUpdate,
    Google.Protobuf.WellKnownTypes.Empty>;

namespace PLUME.Base.Module.Unity.UI.ContentSizeFitter
{
    [Preserve]
    public class ContentSizeFitterRecorderModule : ComponentRecorderModule<UnityEngine.UI.ContentSizeFitter, ContentSizeFitterFrameData>
    {
        private readonly FrameSamples<ContentSizeFitterSafeRef, ContentSizeFitterCreate, ContentSizeFitterDestroy,
            ContentSizeFitterUpdate, Empty> _samples =
            new(objSafeRef => new ContentSizeFitterUpdate { Component = GetComponentIdentifierPayload(objSafeRef) });

        protected override void OnObjectMarkedCreated(ContentSizeFitterSafeRef objSafeRef, RecorderContext ctx)
        {
            base.OnObjectMarkedCreated(objSafeRef, ctx);

            var contentSizeFitter = objSafeRef.Component;
            var updateSample = _samples.Update(objSafeRef);
            updateSample.HorizontalFit = contentSizeFitter.horizontalFit.ToPayload();
            updateSample.VerticalFit = contentSizeFitter.verticalFit.ToPayload();
            _samples.Create(objSafeRef,
                new ContentSizeFitterCreate { Component = GetComponentIdentifierPayload(objSafeRef) });
        }

        protected override void OnObjectMarkedDestroyed(ContentSizeFitterSafeRef objSafeRef, RecorderContext ctx)
        {
            base.OnObjectMarkedDestroyed(objSafeRef, ctx);
            _samples.Destroy(objSafeRef,
                new ContentSizeFitterDestroy { Component = GetComponentIdentifierPayload(objSafeRef) });
        }


        protected override ContentSizeFitterFrameData CollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            var frameData = ContentSizeFitterFrameData.Pool.Get();
            _samples.CopyTo(frameData);
            return frameData;
        }

        protected override void OnStopRecording(RecorderContext ctx)
        {
            base.OnStopRecording(ctx);
            _samples.Clear();
        }

        protected override void AfterCollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            base.AfterCollectFrameData(frameInfo, ctx);
            _samples.Clear();
        }
    }
}