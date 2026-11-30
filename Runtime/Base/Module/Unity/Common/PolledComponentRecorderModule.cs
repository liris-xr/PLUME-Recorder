using System.Collections.Generic;
using Google.Protobuf;
using PLUME.Base.Hooks;
using PLUME.Core.Object.SafeRef;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Sample.Unity;
using UnityEngine;
using static PLUME.Core.Utils.SampleUtils;

namespace PLUME.Base.Module.Unity.Common
{
    /// <summary>
    /// Records a component by polling it once per frame and emitting an update sample holding only the properties
    /// that changed since the last recorded state.
    /// <para>
    /// Polling is used for state written outside hooked calls (engine internals, Animator bindings, layout rebuilds).
    /// The first poll of a component, or its creation, records every property.
    /// </para>
    /// </summary>
    /// <typeparam name="TC">Recorded component type. Derived component types are recorded too.</typeparam>
    /// <typeparam name="TState">Snapshot of the recorded properties, compared frame to frame.</typeparam>
    public abstract class PolledComponentRecorderModule<TC, TState, TCreate, TDestroy, TUpdate, TEvent> :
        ComponentRecorderModule<TC, ComponentFrameData<TCreate, TDestroy, TUpdate, TEvent>>
        where TC : Component
        where TState : struct
        where TCreate : IMessage
        where TDestroy : IMessage
        where TUpdate : IMessage
        where TEvent : IMessage
    {
        private readonly RecordedObjectStates<TState> _lastStates;

        // With PollOnlyChanged: components notified as changed since the last poll, and animated components.
        private readonly RecordedObjectStates<bool> _changed;
        private readonly RecordedObjectStates<bool> _animated;

        private readonly List<TCreate> _createSamples = new();
        private readonly List<TDestroy> _destroySamples = new();
        private readonly List<TUpdate> _updateSamples = new();
        private readonly List<TEvent> _eventSamples = new();

        private UpdateSampleBuilder _builder;

        protected PolledComponentRecorderModule()
        {
            _lastStates = CreateObjectStates<TState>();
            _changed = CreateObjectStates<bool>();
            _animated = CreateObjectStates<bool>();
        }

        /// <summary>
        /// Whether a component is only polled when it may have changed: after a change notified by
        /// <see cref="ChangeHooks"/> (or <see cref="InvalidateState"/>), or every frame when it can be animated, as
        /// animation writes its state without notification. Only valid for components that nothing else (physics,
        /// layout, the engine) changes. Otherwise every component is polled every frame.
        /// </summary>
        protected virtual bool PollOnlyChanged => false;

        /// <summary>Whether creation and destruction samples are emitted. Disabled for modules recording a facet
        /// of a component whose lifecycle is already recorded by another module.</summary>
        protected virtual bool RecordLifecycle => true;

        protected abstract TCreate CreateCreateSample(ComponentIdentifier id);

        protected abstract TDestroy CreateDestroySample(ComponentIdentifier id);

        protected abstract TUpdate CreateUpdateSample(ComponentIdentifier id);

        protected abstract TState ReadState(TC component);

        /// <summary>
        /// Whether a component polled only when notified changed without notification, e.g. a camera's output size
        /// with the window. Called every frame: must be cheap.
        /// </summary>
        protected virtual bool ChangedWithoutNotification(TC component, in TState previous) => false;

        /// <summary>
        /// Writes into <c>sample.Get()</c> every property of <paramref name="current"/> that differs from
        /// <paramref name="previous"/>, or every property when <paramref name="hasPrevious"/> is false. The update
        /// sample is only allocated on the first <c>Get()</c>, so an unchanged component allocates nothing.
        /// </summary>
        protected abstract void WriteChanges(bool hasPrevious, in TState previous, in TState current,
            UpdateSampleBuilder sample);

        /// <summary>Lazily creates the update sample of the component being polled.</summary>
        protected sealed class UpdateSampleBuilder
        {
            private readonly PolledComponentRecorderModule<TC, TState, TCreate, TDestroy, TUpdate, TEvent> _module;
            internal IComponentSafeRef<TC> SafeRef;
            internal TUpdate Sample;
            internal bool HasSample;

            internal UpdateSampleBuilder(
                PolledComponentRecorderModule<TC, TState, TCreate, TDestroy, TUpdate, TEvent> module)
            {
                _module = module;
            }

            public TUpdate Get()
            {
                if (HasSample)
                    return Sample;

                Sample = _module.CreateUpdateSample(GetComponentIdentifierPayload(SafeRef));
                HasSample = true;
                return Sample;
            }
        }

        protected void AddEventSample(TEvent sample) => _eventSamples.Add(sample);

        /// <summary>Records every property at the next poll, for changes that the polled state cannot detect.</summary>
        protected void InvalidateState(IComponentSafeRef<TC> objSafeRef)
        {
            if (!TryGetRecordedObjectIndex(objSafeRef.Identifier, out var index))
                return;

            _lastStates.Reset(index);
            _changed[index] = true;
        }

        protected override void OnCreate(RecorderContext ctx)
        {
            base.OnCreate(ctx);

            if (!PollOnlyChanged)
                return;

            ChangeHooks.OnChanged += obj => OnChanged(obj, ctx);
            GameObjectHooks.OnComponentAdded += (_, component) => OnComponentAdded(component, ctx);
        }

        protected override void OnStartRecordingObject(IComponentSafeRef<TC> objSafeRef, RecorderContext ctx)
        {
            base.OnStartRecordingObject(objSafeRef, ctx);

            if (PollOnlyChanged && TryGetRecordedObjectIndex(objSafeRef.Identifier, out var index))
                _animated[index] = AnimatedComponents.CanBeAnimated(objSafeRef.Component);
        }

        private void OnChanged(Object obj, RecorderContext ctx)
        {
            if (obj is TC component && ctx.IsRecordingWith(this) &&
                TryGetRecordedObjectIndex(ctx.SafeRefProvider.GetOrCreateComponentSafeRef(component).Identifier,
                    out var index))
                _changed[index] = true;
        }

        // Components under an animator added afterwards can be animated from now on.
        private void OnComponentAdded(Component component, RecorderContext ctx)
        {
            if (!AnimatedComponents.IsAnimator(component) || !ctx.IsRecordingWith(this))
                return;

            var recorded = RecordedComponents;
            for (var i = 0; i < recorded.Count; i++)
            {
                var recordedComponent = recorded[i].Component;
                if (recordedComponent != null && recordedComponent.transform.IsChildOf(component.transform))
                    _animated[i] = true;
            }
        }

        protected override void OnObjectMarkedCreated(IComponentSafeRef<TC> objSafeRef, RecorderContext ctx)
        {
            base.OnObjectMarkedCreated(objSafeRef, ctx);

            if (RecordLifecycle)
                _createSamples.Add(CreateCreateSample(GetComponentIdentifierPayload(objSafeRef)));

            // Record the full state now rather than at the next poll, so the update lands in the creation frame.
            if (!TryGetRecordedObjectIndex(objSafeRef.Identifier, out var index))
                return;

            _lastStates.Reset(index);
            PollComponent(objSafeRef, index);
        }

        protected override void OnObjectMarkedDestroyed(IComponentSafeRef<TC> objSafeRef, RecorderContext ctx)
        {
            base.OnObjectMarkedDestroyed(objSafeRef, ctx);

            if (RecordLifecycle)
                _destroySamples.Add(CreateDestroySample(GetComponentIdentifierPayload(objSafeRef)));
        }

        protected override void OnStopRecording(RecorderContext ctx)
        {
            base.OnStopRecording(ctx);
            _createSamples.Clear();
            _destroySamples.Clear();
            _updateSamples.Clear();
            _eventSamples.Clear();
        }

        protected override ComponentFrameData<TCreate, TDestroy, TUpdate, TEvent> CollectFrameData(
            FrameInfo frameInfo, RecorderContext ctx)
        {
            var recorded = RecordedComponents;

            for (var i = 0; i < recorded.Count; i++)
            {
                if (PollOnlyChanged && !_animated[i] && !_changed[i] && !HasUnnotifiedChange(recorded[i], i))
                    continue;

                _changed[i] = false;
                PollComponent(recorded[i], i);
            }

            var frameData = ComponentFrameData<TCreate, TDestroy, TUpdate, TEvent>.Pool.Get();
            frameData.AddCreateSamples(_createSamples);
            frameData.AddDestroySamples(_destroySamples);
            frameData.AddUpdateSamples(_updateSamples);
            frameData.AddEventSamples(_eventSamples);
            return frameData;
        }

        protected override void AfterCollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            base.AfterCollectFrameData(frameInfo, ctx);
            _createSamples.Clear();
            _destroySamples.Clear();
            _updateSamples.Clear();
            _eventSamples.Clear();
        }

        private bool HasUnnotifiedChange(IComponentSafeRef<TC> objSafeRef, int index) =>
            objSafeRef.Component != null && _lastStates.TryGet(index, out var previous) &&
            ChangedWithoutNotification(objSafeRef.Component, previous);

        private void PollComponent(IComponentSafeRef<TC> objSafeRef, int index)
        {
            var component = objSafeRef.Component;

            // Destroyed but not yet removed from the recorded objects.
            if (component == null)
                return;

            var current = ReadState(component);
            var hasPrevious = _lastStates.TryGet(index, out var previous);

            _builder ??= new UpdateSampleBuilder(this);
            _builder.SafeRef = objSafeRef;
            _builder.HasSample = false;
            _builder.Sample = default;

            WriteChanges(hasPrevious, previous, current, _builder);

            if (_builder.HasSample)
                _updateSamples.Add(_builder.Sample);

            _builder.SafeRef = null;
            _builder.Sample = default;
            _lastStates.Set(index, current);
        }
    }
}
