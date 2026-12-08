using PLUME.Base.Module.Unity.Common;
using Google.Protobuf.WellKnownTypes;
#if USE_XRITK_2 || USE_XRITK_3
using System;
using System.Collections.Generic;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Sample.Unity.XRITK;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Scripting;
using UnityEngine.XR.Interaction.Toolkit;
using static PLUME.Core.Utils.SampleUtils;
using XRBaseInteractableFrameData = PLUME.Base.Module.Unity.Common.ComponentFrameData<
    PLUME.Sample.Unity.XRITK.XRBaseInteractableCreate,
    PLUME.Sample.Unity.XRITK.XRBaseInteractableDestroy,
    PLUME.Sample.Unity.XRITK.XRBaseInteractableUpdate,
    PLUME.Sample.Unity.XRITK.XRITKInteraction>;

#if USE_XRITK_2
using XRBaseInteractableSafeRef =
    PLUME.Core.Object.SafeRef.IComponentSafeRef<UnityEngine.XR.Interaction.Toolkit.XRBaseInteractable>;
#elif USE_XRITK_3
using XRBaseInteractableSafeRef =
    PLUME.Core.Object.SafeRef.IComponentSafeRef<UnityEngine.XR.Interaction.Toolkit.Interactables.XRBaseInteractable>;
#endif

namespace PLUME.Base.Module.Unity.XRITK
{
    [Preserve]
#if USE_XRITK_2
    public class XRBaseInteractableRecorderModule : ComponentRecorderModule<UnityEngine.XR.Interaction.Toolkit.XRBaseInteractable, XRBaseInteractableFrameData>
#elif USE_XRITK_3
    public class XRBaseInteractableRecorderModule : ComponentRecorderModule<
        UnityEngine.XR.Interaction.Toolkit.Interactables.XRBaseInteractable, XRBaseInteractableFrameData>
#endif
    {
        private FrameSamples<XRBaseInteractableSafeRef, XRBaseInteractableCreate, XRBaseInteractableDestroy,
            XRBaseInteractableUpdate, XRITKInteraction> _samples;

        // Listeners must be removed with the delegate instances that were added: a new lambda never matches.
        private readonly Dictionary<XRBaseInteractableSafeRef, Action> _unsubscribers = new();

        private RecorderContext _ctx;

        protected override void OnCreate(RecorderContext ctx)
        {
            base.OnCreate(ctx);
            _samples = new(objSafeRef =>
                new XRBaseInteractableUpdate { Component = ctx.GetComponentIdentifierPayload(objSafeRef) });
        }

        protected override void OnStartRecording(RecorderContext ctx)
        {
            base.OnStartRecording(ctx);
            _ctx = ctx;
        }

        protected override void OnStartRecordingObject(XRBaseInteractableSafeRef objSafeRef,
            RecorderContext ctx)
        {
            base.OnStartRecordingObject(objSafeRef, ctx);
            var interactable = objSafeRef.Component;
            var unsubscribers = new[]
            {
                Subscribe(interactable.hoverEntered,
                    args => OnInteraction(objSafeRef, args.interactorObject, XRITKInteractionType.HoverEnter)),
                Subscribe(interactable.hoverExited,
                    args => OnInteraction(objSafeRef, args.interactorObject, XRITKInteractionType.HoverExit)),
                Subscribe(interactable.selectEntered,
                    args => OnInteraction(objSafeRef, args.interactorObject, XRITKInteractionType.SelectEnter)),
                Subscribe(interactable.selectExited,
                    args => OnInteraction(objSafeRef, args.interactorObject, XRITKInteractionType.SelectExit)),
                Subscribe(interactable.activated,
                    args => OnInteraction(objSafeRef, args.interactorObject, XRITKInteractionType.ActivateEnter)),
                Subscribe(interactable.deactivated,
                    args => OnInteraction(objSafeRef, args.interactorObject, XRITKInteractionType.ActivateExit))
            };
            _unsubscribers[objSafeRef] = () =>
            {
                foreach (var unsubscribe in unsubscribers)
                    unsubscribe();
            };
        }

        protected override void OnStopRecording(RecorderContext ctx)
        {
            base.OnStopRecording(ctx);

            foreach (var unsubscribe in _unsubscribers.Values)
                unsubscribe();

            _unsubscribers.Clear();
            _samples.Clear();
        }

        private static Action Subscribe<T>(UnityEvent<T> unityEvent, UnityAction<T> listener)
        {
            unityEvent.AddListener(listener);
            return () => unityEvent.RemoveListener(listener);
        }

        protected override void OnStopRecordingObject(XRBaseInteractableSafeRef objSafeRef,
            RecorderContext ctx)
        {
            base.OnStopRecordingObject(objSafeRef, ctx);
            if (_unsubscribers.Remove(objSafeRef, out var unsubscribe))
                unsubscribe();
        }

        protected override void OnObjectMarkedCreated(XRBaseInteractableSafeRef objSafeRef, RecorderContext ctx)
        {
            base.OnObjectMarkedCreated(objSafeRef, ctx);

            _samples.Create(objSafeRef, new XRBaseInteractableCreate
                { Component = ctx.GetComponentIdentifierPayload(objSafeRef) });
            RecordInteractors(objSafeRef, ctx);
        }

        protected override void OnObjectMarkedDestroyed(XRBaseInteractableSafeRef objSafeRef, RecorderContext ctx)
        {
            base.OnObjectMarkedDestroyed(objSafeRef, ctx);
            _samples.Destroy(objSafeRef, new XRBaseInteractableDestroy
                { Component = ctx.GetComponentIdentifierPayload(objSafeRef) });
        }

        private void OnInteraction(XRBaseInteractableSafeRef objSafeRef, object interactor,
            XRITKInteractionType type)
        {
            // Also raised by its destruction, after its destroy sample.
            if (!_ctx.IsRecordingWith(this) || IsStoppingRecordingObject(objSafeRef.Identifier))
                return;

            _samples.Event(new XRITKInteraction
            {
                Interactable = _ctx.GetComponentIdentifierPayload(objSafeRef),
                Interactor = _ctx.GetComponentIdentifierPayload(interactor as Component),
                Type = type
            });

            // Activation is momentary: it has no state.
            if (type is not (XRITKInteractionType.ActivateEnter or XRITKInteractionType.ActivateExit))
                RecordInteractors(objSafeRef, _ctx);
        }

        // The interactors hovering and selecting it, whole: when they change, and at its creation, keyframes included.
        // XRI updates them before raising the interaction events.
        private void RecordInteractors(XRBaseInteractableSafeRef objSafeRef, RecorderContext ctx)
        {
            var interactable = objSafeRef.Component;
            var update = _samples.Update(objSafeRef);
            update.Hovering = ToPayload(interactable.interactorsHovering, ctx);
            update.Selecting = ToPayload(interactable.interactorsSelecting, ctx);
        }

        private static XRBaseInteractableUpdate.Types.Interactors ToPayload<T>(List<T> interactors,
            RecorderContext ctx) where T : class
        {
            var payload = new XRBaseInteractableUpdate.Types.Interactors();
            foreach (var interactor in interactors)
                payload.Ids.Add(ctx.GetComponentIdentifierPayload(interactor as Component));
            return payload;
        }

        protected override XRBaseInteractableFrameData CollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            var frameData = XRBaseInteractableFrameData.Pool.Get();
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
#endif