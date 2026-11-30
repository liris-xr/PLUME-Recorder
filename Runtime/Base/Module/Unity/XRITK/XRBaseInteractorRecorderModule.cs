using PLUME.Base.Module.Unity.Common;
using Google.Protobuf.WellKnownTypes;
#if USE_XRITK_2 || USE_XRITK_3
using System.Collections.Generic;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Sample.Unity.XRITK;
using UnityEngine.Scripting;
using UnityEngine.XR.Interaction.Toolkit;
using static PLUME.Core.Utils.SampleUtils;
using XRBaseInteractorFrameData = PLUME.Base.Module.Unity.Common.ComponentFrameData<
    PLUME.Sample.Unity.XRITK.XRBaseInteractorCreate,
    PLUME.Sample.Unity.XRITK.XRBaseInteractorDestroy,
    PLUME.Sample.Unity.XRITK.XRBaseInteractorUpdate,
    Google.Protobuf.WellKnownTypes.Empty>;

#if USE_XRITK_2
using XRBaseInteractorSafeRef =
    PLUME.Core.Object.SafeRef.IComponentSafeRef<UnityEngine.XR.Interaction.Toolkit.XRBaseInteractor>;
#elif USE_XRITK_3
using XRBaseInteractorSafeRef =
    PLUME.Core.Object.SafeRef.IComponentSafeRef<UnityEngine.XR.Interaction.Toolkit.Interactors.XRBaseInteractor>;
#endif

namespace PLUME.Base.Module.Unity.XRITK
{
    [Preserve]
#if USE_XRITK_2
    public class XRBaseInteractorRecorderModule : ComponentRecorderModule<UnityEngine.XR.Interaction.Toolkit.XRBaseInteractor, XRBaseInteractorFrameData>
#elif USE_XRITK_3
    public class XRBaseInteractorRecorderModule : ComponentRecorderModule<
        UnityEngine.XR.Interaction.Toolkit.Interactors.XRBaseInteractor, XRBaseInteractorFrameData>
#endif
    {
        private readonly FrameSamples<XRBaseInteractorSafeRef, XRBaseInteractorCreate, XRBaseInteractorDestroy,
            XRBaseInteractorUpdate, Empty> _samples =
            new(objSafeRef => new XRBaseInteractorUpdate { Component = GetComponentIdentifierPayload(objSafeRef) });

        private RecorderContext _ctx;

        protected override void OnStartRecording(RecorderContext ctx)
        {
            base.OnStartRecording(ctx);
            _ctx = ctx;
        }

        protected override void OnObjectMarkedCreated(XRBaseInteractorSafeRef objSafeRef, RecorderContext ctx)
        {
            base.OnObjectMarkedCreated(objSafeRef, ctx);
            var interactor = objSafeRef.Component;
            var interactorUpdate = _samples.Update(objSafeRef);
            interactorUpdate.Enabled = interactor.enabled;
            _samples.Create(objSafeRef,
                new XRBaseInteractorCreate { Component = GetComponentIdentifierPayload(objSafeRef) });
        }

        protected override void OnObjectMarkedDestroyed(XRBaseInteractorSafeRef objSafeRef, RecorderContext ctx)
        {
            base.OnObjectMarkedDestroyed(objSafeRef, ctx);
            _samples.Destroy(objSafeRef, new XRBaseInteractorDestroy
                { Component = GetComponentIdentifierPayload(objSafeRef) });
        }

        protected override XRBaseInteractorFrameData CollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            var frameData = XRBaseInteractorFrameData.Pool.Get();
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
#endif