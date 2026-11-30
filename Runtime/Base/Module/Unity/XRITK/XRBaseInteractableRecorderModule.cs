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
        private readonly FrameSamples<XRBaseInteractableSafeRef, XRBaseInteractableCreate, XRBaseInteractableDestroy,
            XRBaseInteractableUpdate, XRITKInteraction> _samples =
            new(objSafeRef => new XRBaseInteractableUpdate { Component = GetComponentIdentifierPayload(objSafeRef) });

        // Listeners must be removed with the delegate instances that were added: a new lambda never matches.
        private readonly Dictionary<XRBaseInteractableSafeRef, Action> _unsubscribers = new();

        private RecorderContext _ctx;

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
                Subscribe(interactable.hoverEntered, args => OnHoverEntered(objSafeRef, args)),
                Subscribe(interactable.hoverExited, args => OnHoverExited(objSafeRef, args)),
                Subscribe(interactable.selectEntered, args => OnSelectEntered(objSafeRef, args)),
                Subscribe(interactable.selectExited, args => OnSelectExited(objSafeRef, args)),
                Subscribe(interactable.activated, args => OnActivateEnter(objSafeRef, args)),
                Subscribe(interactable.deactivated, args => OnActivateExit(objSafeRef, args))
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

            var interactable = objSafeRef.Component;
            var interactableUpdate = _samples.Update(objSafeRef);
            interactableUpdate.Enabled = interactable.enabled;
            _samples.Create(objSafeRef, new XRBaseInteractableCreate
                { Component = GetComponentIdentifierPayload(objSafeRef) });
        }

        protected override void OnObjectMarkedDestroyed(XRBaseInteractableSafeRef objSafeRef, RecorderContext ctx)
        {
            base.OnObjectMarkedDestroyed(objSafeRef, ctx);
            _samples.Destroy(objSafeRef, new XRBaseInteractableDestroy
                { Component = GetComponentIdentifierPayload(objSafeRef) });
        }

        private void OnHoverEntered(XRBaseInteractableSafeRef objSafeRef, HoverEnterEventArgs args)
        {
            if (!_ctx.IsRecordingWith(this))
                return;
            
            var interactor = (Component) args.interactorObject;
            
            var interactableHoverEnter = new XRITKInteraction
            {
                Interactable = GetComponentIdentifierPayload(objSafeRef),
                Interactor = GetComponentIdentifierPayload(interactor),
                Type = XRITKInteractionType.HoverEnter
            };

            _samples.Event(interactableHoverEnter);
        }

        private void OnHoverExited(XRBaseInteractableSafeRef objSafeRef, HoverExitEventArgs args)
        {
            if (!_ctx.IsRecordingWith(this))
                return;

            var interactor = (Component) args.interactorObject;
            
            var interactableHoverExit = new XRITKInteraction
            {
                Interactable = GetComponentIdentifierPayload(objSafeRef),
                Interactor = GetComponentIdentifierPayload(interactor),
                Type = XRITKInteractionType.HoverExit
            };

            _samples.Event(interactableHoverExit);
        }

        private void OnSelectEntered(XRBaseInteractableSafeRef objSafeRef, SelectEnterEventArgs args)
        {
            if (!_ctx.IsRecordingWith(this))
                return;

            var interactor = (Component) args.interactorObject;
            
            var interactableSelectEnter = new XRITKInteraction
            {
                Interactable = GetComponentIdentifierPayload(objSafeRef),
                Interactor = GetComponentIdentifierPayload(interactor),
                Type = XRITKInteractionType.SelectEnter
            };

            _samples.Event(interactableSelectEnter);
        }

        private void OnSelectExited(XRBaseInteractableSafeRef objSafeRef, SelectExitEventArgs args)
        {
            if (!_ctx.IsRecordingWith(this))
                return;

            var interactor = (Component) args.interactorObject;
            
            var interactableSelectExit = new XRITKInteraction
            {
                Interactable = GetComponentIdentifierPayload(objSafeRef),
                Interactor = GetComponentIdentifierPayload(interactor),
                Type = XRITKInteractionType.SelectExit
            };

            _samples.Event(interactableSelectExit);
        }

        private void OnActivateEnter(XRBaseInteractableSafeRef objSafeRef, ActivateEventArgs args)
        {
            if (!_ctx.IsRecordingWith(this))
                return;

            var interactor = (Component) args.interactorObject;
            
            var interactableActivateEnter = new XRITKInteraction
            {
                Interactable = GetComponentIdentifierPayload(objSafeRef),
                Interactor = GetComponentIdentifierPayload(interactor),
                Type = XRITKInteractionType.ActivateEnter
            };
            
            _samples.Event(interactableActivateEnter);
        }

        private void OnActivateExit(XRBaseInteractableSafeRef objSafeRef, DeactivateEventArgs args)
        {
            if (!_ctx.IsRecordingWith(this))
                return;

            var interactor = (Component) args.interactorObject;
            
            var interactableActivateExit = new XRITKInteraction
            {
                Interactable = GetComponentIdentifierPayload(objSafeRef),
                Interactor = GetComponentIdentifierPayload(interactor),
                Type = XRITKInteractionType.ActivateExit
            };
            
            _samples.Event(interactableActivateExit);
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