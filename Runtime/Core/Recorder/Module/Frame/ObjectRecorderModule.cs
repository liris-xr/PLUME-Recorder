using System;
using System.Collections.Generic;
using PLUME.Core.Object;
using PLUME.Core.Object.SafeRef;
using PLUME.Core.Utils;

namespace PLUME.Core.Recorder.Module.Frame
{
    public abstract class ObjectRecorderModule<TObjectIdentifier, TObjectSafeRef, TFrameData> :
        FrameDataRecorderModule<TFrameData>, IObjectRecorderModule
        where TObjectIdentifier : unmanaged, IObjectIdentifier, IEquatable<TObjectIdentifier>
        where TObjectSafeRef : IObjectSafeRef<TObjectIdentifier>
        where TFrameData : IFrameData
    {
        private readonly List<TObjectSafeRef> _recordedObjects = new();

        // Index of each recorded object in _recordedObjects, for constant-time lookup and removal.
        private readonly Dictionary<TObjectIdentifier, int> _recordedObjectIndices = new(1000);

        // Per-object states of the module, kept at the same indices as _recordedObjects.
        private readonly List<IRecordedObjectStates> _objectStates = new();

        // Whether the object was asked to stop being recorded during this frame (it is until the frame is collected).
        private readonly RecordedObjectStates<bool> _stopping;

        /// <summary>
        /// List of objects to remove from the recorded objects list after frame data collection.
        /// </summary>
        private readonly List<TObjectSafeRef> _objectsToStopRecording = new();

        // Objects destroyed without the hooks seeing it are found by checking a few of them each frame, round-robin,
        // at a constant cost whatever the number of recorded objects.
        private const int LivenessChecksPerFrame = 16;
        private int _nextLivenessCheck;

        protected ObjectRecorderModule()
        {
            _stopping = CreateObjectStates<bool>();
        }

        /// <summary>
        /// The recorded objects, for the per-frame work: the ones being stopped are left out, so that nothing is recorded
        /// of an object after its destruction.
        /// </summary>
        protected RecordedObjectsView<TObjectSafeRef> RecordedObjects => new(_recordedObjects, _stopping);

        protected override void OnStopRecording(RecorderContext ctx)
        {
            base.OnStopRecording(ctx);
            _recordedObjects.Clear();
            _recordedObjectIndices.Clear();
            foreach (var states in _objectStates)
                states.Clear();
            _objectsToStopRecording.Clear();
        }

        public bool StartRecordingObject(IObjectSafeRef objSafeRef, bool markCreated, RecorderContext ctx)
        {
            CheckIsRecording(ctx);

            if (objSafeRef is not TObjectSafeRef tObjSafeRef)
                return false;

            return StartRecordingObject(tObjSafeRef, markCreated, ctx);
        }

        public bool StopRecordingObject(IObjectSafeRef objSafeRef, bool markDestroyed, RecorderContext ctx)
        {
            CheckIsRecording(ctx);

            if (objSafeRef is not TObjectSafeRef tObjSafeRef)
                return false;

            return StopRecordingObject(tObjSafeRef, markDestroyed, ctx);
        }

        public bool StartRecordingObject(TObjectSafeRef objSafeRef, bool markCreated, RecorderContext ctx)
        {
            CheckIsRecording(ctx);

            // Null safe refs are produced for objects that cannot be identified (e.g. components on
            // hidden HideAndDontSave GameObjects that are not part of a valid scene, such as the HDRP
            // default camera/light singletons). Recording them would dereference a null Object.
            if (objSafeRef.IsNull)
                return false;

            // Stopped and started again in the same frame: it stays recorded, destroyed then created again.
            if (_recordedObjectIndices.TryGetValue(objSafeRef.Identifier, out var index) && _stopping[index])
            {
                _stopping[index] = false;
                _objectsToStopRecording.Remove(objSafeRef);
                if (markCreated)
                    OnObjectMarkedCreated(objSafeRef, ctx);
                return true;
            }

            // If we fail to add the object, this means that it is already being recorded.
            if (!_recordedObjectIndices.TryAdd(objSafeRef.Identifier, _recordedObjects.Count))
                return false;

            using var _ = SampleUtils.ConvertingObject(objSafeRef.Object);

            _recordedObjects.Add(objSafeRef);
            foreach (var states in _objectStates)
                states.Add();

            try
            {
                OnStartRecordingObject(objSafeRef, ctx);
            }
            catch (Exception e)
            {
                // Roll back so that the module never iterates over a half-registered object.
                RemoveRecordedObject(objSafeRef.Identifier);
                ModuleFaults.ReportObjectFailure(this, nameof(OnStartRecordingObject), e, objSafeRef.Object);
                return false;
            }

            if (markCreated)
            {
                try
                {
                    OnObjectMarkedCreated(objSafeRef, ctx);
                }
                catch (Exception e)
                {
                    // The object stays recorded: only its creation sample is missing.
                    ModuleFaults.ReportObjectFailure(this, nameof(OnObjectMarkedCreated), e, objSafeRef.Object);
                }
            }

            return true;
        }

        public bool StopRecordingObject(TObjectSafeRef objSafeRef, bool markDestroyed, RecorderContext ctx)
        {
            CheckIsRecording(ctx);

            // Not recorded, or already stopping in this frame.
            if (!_recordedObjectIndices.TryGetValue(objSafeRef.Identifier, out var index) || _stopping[index])
                return false;

            // Deferred removal (after frame data collection)
            _stopping[index] = true;
            _objectsToStopRecording.Add(objSafeRef);

            if (markDestroyed)
            {
                try
                {
                    OnObjectMarkedDestroyed(objSafeRef, ctx);
                }
                catch (Exception e)
                {
                    ModuleFaults.ReportObjectFailure(this, nameof(OnObjectMarkedDestroyed), e, objSafeRef.Object);
                }
            }

            return true;
        }

        /// <summary>
        /// Stops recording an object at once rather than after the frame data is collected, without marking it
        /// destroyed: for an object that must not be kept until then. Nothing more is recorded about it.
        /// </summary>
        protected void StopRecordingObjectNow(TObjectSafeRef objSafeRef, RecorderContext ctx)
        {
            if (!_recordedObjectIndices.TryGetValue(objSafeRef.Identifier, out var index))
                return;

            if (_stopping[index])
                _objectsToStopRecording.Remove(objSafeRef);

            RemoveRecordedObject(objSafeRef.Identifier);
            OnStopRecordingObject(objSafeRef, ctx);
        }

        /// <summary>
        /// Isolates an object that failed in a per-frame loop: it stops being recorded, so that it does not fail every
        /// frame, without being marked destroyed, so that the replay keeps its last state. The others keep being
        /// recorded.
        /// </summary>
        protected void StopRecordingFailedObject(TObjectSafeRef objSafeRef, string phase, Exception exception,
            RecorderContext ctx)
        {
            ModuleFaults.ReportObjectFailure(this, phase, exception, objSafeRef.Object);
            StopRecordingObject(objSafeRef, false, ctx);
        }

        /// <summary>
        /// An event about an object this module records, that a handler failed on: that object stops being recorded, as
        /// in <see cref="StopRecordingFailedObject"/>, and the module keeps recording the others.
        /// </summary>
        private protected override void OnHandlerFailed(Exception exception, RecorderContext ctx, params object[] args)
        {
            if (ctx.IsRecordingWith(this))
            {
                foreach (var arg in args)
                {
                    if (arg is UnityEngine.Object obj && obj != null && TryGetRecordedObject(obj, ctx, out var objSafeRef))
                    {
                        StopRecordingFailedObject(objSafeRef, EventHandlerFailure, exception, ctx);
                        return;
                    }
                }
            }

            base.OnHandlerFailed(exception, ctx, args);
        }

        /// <summary>For a failed event handler: whether the object is one this module records, and its safe ref.</summary>
        private protected virtual bool TryGetRecordedObject(UnityEngine.Object obj, RecorderContext ctx,
            out TObjectSafeRef objSafeRef)
        {
            objSafeRef = default;
            return false;
        }

        Type IObjectRecorderModule.ObjectType => ObjectType;

        /// <summary>The type of the recorded objects, derived types included.</summary>
        internal abstract Type ObjectType { get; }

        void IObjectRecorderModule.StopRecordingDestroyedObjects(RecorderContext ctx)
        {
            // ReSharper disable once ForCanBeConvertedToForeach
            for (var i = 0; i < _recordedObjects.Count; i++)
            {
                var objSafeRef = _recordedObjects[i];
                if (IsDestroyed(objSafeRef))
                    StopRecordingObject(objSafeRef, true, ctx);
            }
        }

        // Every recorded object is recorded created again, with its full state.
        protected override void OnKeyframe(RecorderContext ctx)
        {
            base.OnKeyframe(ctx);

            foreach (var (_, objSafeRef) in RecordedObjects)
            {
                using var _ = SampleUtils.ConvertingObject(objSafeRef.Object);
                try
                {
                    OnObjectMarkedCreated(objSafeRef, ctx);
                }
                catch (Exception e)
                {
                    ModuleFaults.ReportObjectFailure(this, nameof(OnObjectMarkedCreated), e, objSafeRef.Object);
                }
            }
        }

        protected override void BeforeCollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            base.BeforeCollectFrameData(frameInfo, ctx);

            var checks = Math.Min(LivenessChecksPerFrame, _recordedObjects.Count);
            for (var i = 0; i < checks; i++)
            {
                _nextLivenessCheck = (_nextLivenessCheck + 1) % _recordedObjects.Count;
                var objSafeRef = _recordedObjects[_nextLivenessCheck];

                if (IsDestroyed(objSafeRef) && !_stopping[_nextLivenessCheck])
                {
                    ctx.RequestDestroyedObjectsSweep();
                    return;
                }
            }
        }

        protected override void AfterCollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            base.AfterCollectFrameData(frameInfo, ctx);

            foreach (var toRemove in _objectsToStopRecording)
            {
                RemoveRecordedObject(toRemove.Identifier);

                try
                {
                    OnStopRecordingObject(toRemove, ctx);
                }
                catch (Exception e)
                {
                    ModuleFaults.ReportObjectFailure(this, nameof(OnStopRecordingObject), e, toRemove.Object);
                }
            }

            _objectsToStopRecording.Clear();
        }

        private void RemoveRecordedObject(TObjectIdentifier identifier)
        {
            if (!_recordedObjectIndices.Remove(identifier, out var index))
                return;

            // Swap back: move the last object (and its states) into the removed one's place.
            var lastIndex = _recordedObjects.Count - 1;
            if (index != lastIndex)
            {
                var last = _recordedObjects[lastIndex];
                _recordedObjects[index] = last;
                _recordedObjectIndices[last.Identifier] = index;
            }

            _recordedObjects.RemoveAt(lastIndex);
            foreach (var states in _objectStates)
                states.RemoveSwapBack(index);
        }

        /// <summary>Creates a per-object state store. To be called once, from the module's constructor.</summary>
        protected RecordedObjectStates<T> CreateObjectStates<T>()
        {
            var states = new RecordedObjectStates<T>();
            _objectStates.Add(states);
            return states;
        }

        /// <summary>
        /// Keeps a per-object store of the module's own (e.g. one read by jobs) at the recorded objects' indices. To be
        /// called once, from the module's constructor.
        /// </summary>
        private protected void AddObjectStates(IRecordedObjectStates states)
        {
            _objectStates.Add(states);
        }

        /// <summary>Index of a recorded object in <see cref="RecordedObjects"/> and in the object states.</summary>
        protected bool TryGetRecordedObjectIndex(TObjectIdentifier identifier, out int index)
        {
            return _recordedObjectIndices.TryGetValue(identifier, out index);
        }

        protected virtual bool IsDestroyed(TObjectSafeRef objSafeRef)
        {
            return objSafeRef.Object == null;
        }

        /// <summary>Whether the object is recorded and not being stopped: a stopped object records no more sample.
        /// </summary>
        public bool IsRecordingObject(TObjectSafeRef objSafeRef) => IsRecordingObject(objSafeRef.Identifier);

        /// <inheritdoc cref="IsRecordingObject(TObjectSafeRef)"/>
        protected bool IsRecordingObject(TObjectIdentifier identifier)
        {
            return _recordedObjectIndices.TryGetValue(identifier, out var index) && !_stopping[index];
        }

        protected void CheckIsRecording(RecorderContext ctx)
        {
            if (!ctx.IsRecording)
                throw new InvalidOperationException("Recorder module is not recording.");
        }

        protected virtual void OnStartRecordingObject(TObjectSafeRef objSafeRef, RecorderContext ctx)
        {
        }

        protected virtual void OnStopRecordingObject(TObjectSafeRef objSafeRef, RecorderContext ctx)
        {
        }

        protected virtual void OnObjectMarkedCreated(TObjectSafeRef objSafeRef, RecorderContext ctx)
        {
        }

        protected virtual void OnObjectMarkedDestroyed(TObjectSafeRef objSafeRef, RecorderContext ctx)
        {
        }
    }
}