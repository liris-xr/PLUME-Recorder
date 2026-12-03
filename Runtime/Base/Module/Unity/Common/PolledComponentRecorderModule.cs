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
    /// that differ from their last recorded value.
    /// <para>
    /// Polling is used for state written outside hooked calls (engine internals, Animator bindings, layout rebuilds).
    /// The first poll of a component, or its creation, records every property.
    /// </para>
    /// </summary>
    /// <typeparam name="TC">Recorded component type. Derived component types are recorded too.</typeparam>
    /// <typeparam name="TState">Snapshot of the recorded properties.</typeparam>
    public abstract class PolledComponentRecorderModule<TC, TState, TCreate, TDestroy, TUpdate, TEvent> :
        ComponentRecorderModule<TC, ComponentFrameData<TCreate, TDestroy, TUpdate, TEvent>>
        where TC : Component
        where TState : struct
        where TCreate : IMessage
        where TDestroy : IMessage
        where TUpdate : IMessage
        where TEvent : IMessage
    {
        private readonly RecordedObjectStates<TState> _recorded;

        // With PollOnlyChanged: components notified as changed, or animated at the last poll. With TracksAnimators:
        // the animator above each one.
        private readonly RecordedObjectStates<bool> _changed;
        private readonly RecordedObjectStates<Behaviour> _animators;

        private readonly FrameSamples<IComponentSafeRef<TC>, TCreate, TDestroy, TUpdate, TEvent> _samples;

        private UpdateSampleBuilder _builder;

        private readonly List<TC> _moved = new();

        // Read once: checked for every component every frame.
        private readonly bool _pollOnlyChanged;
        private readonly bool _tracksAnimators;

        protected PolledComponentRecorderModule()
        {
            _samples = new(objSafeRef => CreateUpdateSample(GetComponentIdentifierPayload(objSafeRef)));
            _recorded = CreateObjectStates<TState>();
            _changed = CreateObjectStates<bool>();
            _pollOnlyChanged = PollOnlyChanged;
            _tracksAnimators = TracksAnimators;
            _animators = CreateObjectStates<Behaviour>();
        }

        /// <summary>
        /// Whether a component is only polled when it may have changed: after a change notified by
        /// <see cref="ChangeHooks"/> (or <see cref="InvalidateState"/>), or every frame while an animator above it is
        /// animating, as animation writes its state without notification. Only valid for components that nothing
        /// else (physics, layout, the engine) changes. Otherwise every component is polled every frame.
        /// </summary>
        protected virtual bool PollOnlyChanged => false;

        /// <summary>
        /// Whether <see cref="IsAnimated"/> is tracked, for state an animator writes without notification. Always
        /// tracked by modules polling only changed components.
        /// </summary>
        protected virtual bool TracksAnimators => PollOnlyChanged;

        /// <summary>Whether an animator above the component being polled is animating it.</summary>
        protected bool IsAnimated { get; private set; }

        /// <summary>Whether the component being polled was notified as changed (see <see cref="PollOnlyChanged"/>).</summary>
        protected bool IsNotified { get; private set; }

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
        protected virtual bool ChangedWithoutNotification(TC component, in TState recorded) => false;

        /// <summary>
        /// Writes into <c>sample.Get()</c> every property of <paramref name="current"/> that differs from
        /// <paramref name="recorded"/>, or every property when <paramref name="full"/>, and updates
        /// <paramref name="recorded"/> with the written properties (see <see cref="StateDiff"/>). The update sample is
        /// only allocated on the first <c>Get()</c>, so an unchanged component allocates nothing.
        /// </summary>
        protected abstract void WriteChanges(bool full, ref TState recorded, in TState current,
            UpdateSampleBuilder sample);

        /// <summary>Lazily creates the update sample of the component being polled.</summary>
        protected sealed class UpdateSampleBuilder
        {
            private readonly FrameSamples<IComponentSafeRef<TC>, TCreate, TDestroy, TUpdate, TEvent> _samples;
            internal IComponentSafeRef<TC> SafeRef;

            internal UpdateSampleBuilder(
                FrameSamples<IComponentSafeRef<TC>, TCreate, TDestroy, TUpdate, TEvent> samples)
            {
                _samples = samples;
            }

            public TUpdate Get() => _samples.Update(SafeRef);
        }

        protected void AddEventSample(TEvent sample) => _samples.Event(sample);

        /// <summary>Records every property at the next poll, for changes that the polled state cannot detect.</summary>
        protected void InvalidateState(IComponentSafeRef<TC> objSafeRef)
        {
            if (!TryGetRecordedObjectIndex(objSafeRef.Identifier, out var index))
                return;

            _recorded.Reset(index);
            _changed[index] = true;
        }

        // Unsubscribed when the module is destroyed, as in ComponentRecorderModule.
        private ChangeHooks.OnChangedDelegate _onChanged;
        private GameObjectHooks.OnComponentAddedDelegate _onComponentAdded;
        private TransformHooks.OnParentChangedDelegate _onParentChanged;

        protected override void OnCreate(RecorderContext ctx)
        {
            base.OnCreate(ctx);

            if (PollOnlyChanged)
                ChangeHooks.OnChanged += _onChanged = obj => OnChanged(obj, ctx);

            if (!TracksAnimators)
                return;

            GameObjectHooks.OnComponentAdded += _onComponentAdded = (_, component) =>
            {
                if (ctx.IsRecordingWith(this))
                    AnimatedComponents.AssignAddedAnimator(component, RecordedComponents, _animators);
            };
            TransformHooks.OnParentChanged += _onParentChanged = (t, _) => OnParentChanged(t, ctx);
        }

        protected override void OnDestroy(RecorderContext ctx)
        {
            base.OnDestroy(ctx);
            ChangeHooks.OnChanged -= _onChanged;
            GameObjectHooks.OnComponentAdded -= _onComponentAdded;
            TransformHooks.OnParentChanged -= _onParentChanged;
        }

        // Moved under another hierarchy: the animator above the moved components may have changed.
        private void OnParentChanged(UnityEngine.Transform t, RecorderContext ctx)
        {
            if (!ctx.IsRecordingWith(this))
                return;

            t.GetComponentsInChildren(true, _moved);
            foreach (var component in _moved)
            {
                if (TryGetRecordedObjectIndex(ctx.SafeRefProvider.GetOrCreateComponentSafeRef(component).Identifier,
                        out var index))
                    _animators[index] = AnimatedComponents.FindAnimator(component);
            }

            _moved.Clear();
        }

        protected override void OnStartRecordingObject(IComponentSafeRef<TC> objSafeRef, RecorderContext ctx)
        {
            base.OnStartRecordingObject(objSafeRef, ctx);

            if (TracksAnimators && TryGetRecordedObjectIndex(objSafeRef.Identifier, out var index))
                _animators[index] = AnimatedComponents.FindAnimator(objSafeRef.Component);
        }

        private void OnChanged(Object obj, RecorderContext ctx)
        {
            if (obj is TC component && ctx.IsRecordingWith(this) &&
                TryGetRecordedObjectIndex(ctx.SafeRefProvider.GetOrCreateComponentSafeRef(component).Identifier,
                    out var index))
                _changed[index] = true;
        }

        protected override void OnObjectMarkedCreated(IComponentSafeRef<TC> objSafeRef, RecorderContext ctx)
        {
            base.OnObjectMarkedCreated(objSafeRef, ctx);

            if (RecordLifecycle)
                _samples.Create(objSafeRef, CreateCreateSample(GetComponentIdentifierPayload(objSafeRef)));

            // Record the full state now rather than at the next poll, so the update lands in the creation frame.
            if (!TryGetRecordedObjectIndex(objSafeRef.Identifier, out var index))
                return;

            _recorded.Reset(index);
            PollComponent(objSafeRef, index);
        }

        protected override void OnObjectMarkedDestroyed(IComponentSafeRef<TC> objSafeRef, RecorderContext ctx)
        {
            base.OnObjectMarkedDestroyed(objSafeRef, ctx);

            if (RecordLifecycle)
                _samples.Destroy(objSafeRef, CreateDestroySample(GetComponentIdentifierPayload(objSafeRef)));
            else
                _samples.Discard(objSafeRef);
        }

        protected override void OnStopRecording(RecorderContext ctx)
        {
            base.OnStopRecording(ctx);
            _samples.Clear();
        }

        protected override ComponentFrameData<TCreate, TDestroy, TUpdate, TEvent> CollectFrameData(
            FrameInfo frameInfo, RecorderContext ctx)
        {
            var recorded = RecordedComponents;
            var animating = new AnimatedComponents.AnimatingQuery();

            for (var i = 0; i < recorded.Count; i++)
            {
                if (IsStoppingRecordingObject(recorded[i].Identifier))
                    continue;

                try
                {
                    var animated = _tracksAnimators && animating.IsAnimating(_animators[i]);
                    var notified = _pollOnlyChanged && _changed[i];
                    if (_pollOnlyChanged && !notified && !animated &&
                        !ChangedWithoutNotification(recorded[i].Component, in _recorded[i]))
                        continue;

                    // Polled once more when its animator stops: disabling it reverts the state it wrote.
                    _changed[i] = animated;
                    IsAnimated = animated;
                    IsNotified = notified;
                    PollComponent(recorded[i], i);
                }
                catch (System.Exception e)
                {
                    StopRecordingFailedObject(recorded[i], nameof(PollComponent), e, ctx);
                }
            }

            IsAnimated = false;
            IsNotified = false;

            var frameData = ComponentFrameData<TCreate, TDestroy, TUpdate, TEvent>.Pool.Get();
            _samples.CopyTo(frameData);
            return frameData;
        }

        protected override void AfterCollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            base.AfterCollectFrameData(frameInfo, ctx);
            _samples.Clear();
        }

        private void PollComponent(IComponentSafeRef<TC> objSafeRef, int index)
        {
            var component = objSafeRef.Component;

            // Destroyed but not yet removed from the recorded objects.
            if (component == null)
                return;

            using var _ = ConvertingObject(component);
            var current = ReadState(component);
            var full = !_recorded.IsSet(index);

            _builder ??= new UpdateSampleBuilder(_samples);
            _builder.SafeRef = objSafeRef;
            WriteChanges(full, ref _recorded.SetRef(index), current, _builder);
            _builder.SafeRef = null;
        }
    }
}
