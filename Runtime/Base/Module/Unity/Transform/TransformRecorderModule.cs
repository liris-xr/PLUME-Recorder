using System;
using System.Collections.Generic;
using PLUME.Base.Hooks;
using PLUME.Base.Module.Unity.Transform.Job;
using PLUME.Base.Settings;
using PLUME.Core;
using PLUME.Core.Object;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Sample.ProtoBurst.Unity;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.Jobs;
using UnityEngine.Scripting;
using static PLUME.Core.Utils.SampleUtils;
using TransformSafeRef = PLUME.Core.Object.SafeRef.IComponentSafeRef<UnityEngine.Transform>;

namespace PLUME.Base.Module.Unity.Transform
{
    [Preserve]
    internal class TransformRecorderModule : ComponentRecorderModule<UnityEngine.Transform, TransformFrameData>,
        IRecordedObjectStates
    {
        // The recorded transforms and their states, at their indices in RecordedComponents: the jobs read them aligned.
        private TransformAccessArray _transformAccessArray;
        private NativeList<TransformState> _alignedStates;
        private NativeQueue<int> _invalidIndices;

        private TransformPositionStateUpdater _transformPositionStateUpdater;

        private readonly HashSet<ComponentIdentifier> _warnedReplacedTransforms = new();

        private int _nCreatedInFrame;
        private int _nDestroyedInFrame;

        // Transforms the replay has, by instance id: the siblings an index counts. Kept when only stopped, as the
        // replay keeps them; removed when marked destroyed, before Unity detaches them at the frame's end.
        private readonly HashSet<int> _replayedTransforms = new();

        // Transforms moved among their siblings (moved, reparented or created). Only they record their index, read when
        // the frame is collected: their siblings shift in the replay as they do here.
        private readonly HashSet<UnityEngine.Transform> _movedTransforms = new();

        private readonly HashSet<UnityEngine.Transform> _movedParents = new();
        private readonly HashSet<UnityEngine.SceneManagement.Scene> _movedScenes = new();
        private readonly List<UnityEngine.GameObject> _roots = new();

        public TransformRecorderModule()
        {
            AddObjectStates(this);
        }

        protected override void OnCreate(RecorderContext ctx)
        {
            base.OnCreate(ctx);

            var settings = ctx.SettingsProvider.GetOrCreate<TransformRecorderModuleSettings>();
            var angularThreshold = settings.AngularThreshold;
            var positionThresholdSq = settings.PositionThreshold * settings.PositionThreshold;
            var scaleThresholdSq = settings.ScaleThreshold * settings.ScaleThreshold;
            _transformPositionStateUpdater =
                new TransformPositionStateUpdater(angularThreshold, positionThresholdSq, scaleThresholdSq);

            _transformAccessArray = new TransformAccessArray(1000);
            _alignedStates = new NativeList<TransformState>(1000, Allocator.Persistent);
            _invalidIndices = new NativeQueue<int>(Allocator.Persistent);

            Subscribe<TransformHooks.OnParentChangedDelegate>(
                h => TransformHooks.OnParentChanged += h, h => TransformHooks.OnParentChanged -= h,
                (t, parent) => OnParentChanged(t, parent, ctx));
            Subscribe<TransformHooks.OnSiblingIndexChangedDelegate>(
                h => TransformHooks.OnSiblingIndexChanged += h, h => TransformHooks.OnSiblingIndexChanged -= h,
                t =>
                {
                    if (ctx.IsRecordingWith(this))
                        MarkMoved(t);
                });
            Subscribe<SceneManagerHooks.OnGameObjectMovedToSceneDelegate>(
                h => SceneManagerHooks.OnGameObjectMovedToScene += h,
                h => SceneManagerHooks.OnGameObjectMovedToScene -= h,
                (go, oldScene, scene) => OnMovedToScene(go, oldScene, scene, ctx));
            Subscribe<GameObjectHooks.OnBeforeTransformReplacedDelegate>(
                h => GameObjectHooks.OnBeforeTransformReplaced += h,
                h => GameObjectHooks.OnBeforeTransformReplaced -= h,
                go => OnBeforeTransformReplaced(go, ctx));
        }

        /// <summary>
        /// Adding a UI component (e.g. an Image) to a GameObject makes Unity replace its Transform by a RectTransform,
        /// which shares its identity: the Transform stops being recorded without being marked destroyed, and the
        /// RectTransform is recorded in its place once notified as added.
        /// </summary>
        private void OnBeforeTransformReplaced(UnityEngine.GameObject go, RecorderContext ctx)
        {
            if (!ctx.IsRecordingWith(this))
                return;

            // Leaves the TransformAccessArray now, not at the frame's end (see GameObjectHooks).
            // shortcut: if AddComponent then fails without replacing it, the transform stops being recorded until its
            // GameObject is recorded again. Unity only refuses conflicting components, which a GameObject without
            // RectTransform hardly has; recording it again is the upgrade if it is ever seen.
            StopRecordingObjectNow(ctx.SafeRefProvider.GetOrCreateComponentSafeRef(go.transform), ctx);
        }

        /// <summary>
        /// Detects a transform replaced by a RectTransform without the hooks seeing it coming, e.g. by a precompiled
        /// plugin adding a UI component. Its TransformAccessArray entry silently became the RectTransform, which is
        /// still recorded through it. It is left untouched: Unity crashes on any change to that entry, and will crash
        /// when the GameObject is destroyed anyway (Unity bug), which the warning lets the user diagnose.
        /// </summary>
        private void WarnIfReplacedOutsideHooks(TransformSafeRef tSafeRef)
        {
            if (tSafeRef.Component != null)
                return;

            // Destroyed with its GameObject, not replaced.
            var go = tSafeRef.GameObjectSafeRef.GameObject;
            if (go == null || !_warnedReplacedTransforms.Add(tSafeRef.Identifier))
                return;

            ErrorReporter.Warn($"{nameof(TransformRecorderModule)}.TransformReplaced.{go.GetInstanceID()}",
                $"The Transform of '{go.name}' was replaced by a RectTransform from code the recorder does not hook " +
                "(e.g. a precompiled plugin adding a UI component). Because of a Unity bug, Unity may crash when this " +
                "GameObject is destroyed. Add the UI component from your own scripts, or record this GameObject " +
                "after it gets its RectTransform.");
        }

        // A transform is destroyed with its GameObject: one gone while its GameObject lives was replaced by a
        // RectTransform outside the hooks, and must be left untouched (see WarnIfReplacedOutsideHooks).
        // Also where a replacement outside the hooks is noticed: these checks visit a few transforms per frame, at a
        // constant cost.
        protected override bool IsDestroyed(TransformSafeRef tSafeRef)
        {
            WarnIfReplacedOutsideHooks(tSafeRef);
            return tSafeRef.GameObjectSafeRef.GameObject == null;
        }

        protected override void OnDestroy(RecorderContext ctx)
        {
            base.OnDestroy(ctx);

            _transformAccessArray.Dispose();
            _alignedStates.Dispose();
            _invalidIndices.Dispose();
        }

        void IRecordedObjectStates.Add()
        {
            var capacity = _transformAccessArray.capacity;
            if (_transformAccessArray.length == capacity)
                _transformAccessArray.capacity = Math.Max(1, 2 * capacity);

            _transformAccessArray.Add(RecordedComponents[RecordedComponents.Count - 1].Component);
            _alignedStates.Add(default);
        }

        void IRecordedObjectStates.RemoveSwapBack(int index)
        {
            _transformAccessArray.RemoveAtSwapBack(index);
            _alignedStates.RemoveAtSwapBack(index);
        }

        void IRecordedObjectStates.Clear()
        {
            _transformAccessArray.SetTransforms(Array.Empty<UnityEngine.Transform>());
            _alignedStates.Clear();
        }

        protected override void OnObjectMarkedCreated(TransformSafeRef tSafeRef, RecorderContext ctx)
        {
            base.OnObjectMarkedCreated(tSafeRef, ctx);

            if (!TryGetRecordedObjectIndex(tSafeRef.Identifier, out var idx))
                return;

            var state = _alignedStates[idx];
            state.Status = TransformState.LifeStatus.AliveCreatedInFrame;
            _alignedStates[idx] = state;
            MarkMoved(tSafeRef.Component);
            
            _nCreatedInFrame++;
        }

        protected override void OnObjectMarkedDestroyed(TransformSafeRef tSafeRef, RecorderContext ctx)
        {
            base.OnObjectMarkedDestroyed(tSafeRef, ctx);

            _replayedTransforms.Remove(tSafeRef.Identifier.RuntimeId);
            if (!TryGetRecordedObjectIndex(tSafeRef.Identifier, out var idx))
                return;

            var state = _alignedStates[idx];
            if (state.Status == TransformState.LifeStatus.AliveCreatedInFrame)
            {
                state.Status = TransformState.LifeStatus.Discarded;
            }
            else
            {
                state.Status = TransformState.LifeStatus.DestroyedInFrame;
                _nDestroyedInFrame++;
            }

            _alignedStates[idx] = state;
        }

        protected override void OnStartRecordingObject(TransformSafeRef tSafeRef, RecorderContext ctx)
        {
            base.OnStartRecordingObject(tSafeRef, ctx);

            var t = tSafeRef.Component;

            var localScale = t.localScale;
            t.GetLocalPositionAndRotation(out var localPosition, out var localRotation);

            var parentSafeRef = ctx.SafeRefProvider.GetOrCreateComponentSafeRef(t.parent);

            var initialState = new TransformState
            {
                Id = new ComponentId(GetComponentIdentifierPayload(tSafeRef).Id),
                LocalPosition = localPosition,
                LocalRotation = localRotation,
                LocalScale = localScale,

                ParentTransformId = new ComponentId(GetComponentIdentifierPayload(parentSafeRef).Id),

                Status = TransformState.LifeStatus.Alive
            };

            if (TryGetRecordedObjectIndex(tSafeRef.Identifier, out var idx))
                _alignedStates[idx] = initialState;
            _replayedTransforms.Add(tSafeRef.Identifier.RuntimeId);
            MarkMoved(t);

            // A GameObject has a single transform: the one it was identified with, if another, was replaced by this
            // one. Still recorded when replaced outside the hooks, it shares this one's identity, so it stops being
            // recorded without being marked destroyed.
            var gameObjectId = tSafeRef.Identifier.GameObject;
            var replaced = new ComponentIdentifier(gameObjectId.TransformRuntimeId, gameObjectId.TransformGuid,
                gameObjectId);
            if (replaced.RuntimeId != tSafeRef.Identifier.RuntimeId &&
                TryGetRecordedObjectIndex(replaced, out var replacedIdx))
                StopRecordingObject(RecordedComponents[replacedIdx], false, ctx);
        }

        private void OnParentChanged(UnityEngine.Transform t, UnityEngine.Transform parent, RecorderContext ctx)
        {
            if (!TryGetRecorded(t, ctx, out var tSafeRef) ||
                !TryGetRecordedObjectIndex(tSafeRef.Identifier, out var idx))
                return;

            var parentSafeRef = ctx.SafeRefProvider.GetOrCreateComponentSafeRef(parent);
            var parentId = new ComponentId(GetComponentIdentifierPayload(parentSafeRef).Id);

            var state = _alignedStates[idx];
            state.ParentTransformIdDirty = parentId.Id != state.ParentTransformId.Id;
            state.ParentTransformId = parentId;
            _alignedStates[idx] = state;
            MarkMoved(t);
        }

        private void OnMovedToScene(UnityEngine.GameObject go, UnityEngine.SceneManagement.Scene oldScene,
            UnityEngine.SceneManagement.Scene scene, RecorderContext ctx)
        {
            // Unity ignores DontDestroyOnLoad on a child, which stays in its scene.
            if (!ctx.IsRecordingWith(this) || oldScene == scene)
                return;

            MarkMoved(go.transform);
        }

        private void MarkMoved(UnityEngine.Transform t)
        {
            if (t != null && _replayedTransforms.Contains(t.GetInstanceID()))
                _movedTransforms.Add(t);
        }

        // The siblings of a transform are the children of its parent or, for a root, the roots of its scene: each is
        // read once, whatever the number of its moved transforms.
        private void UpdateMovedSiblingIndices(RecorderContext ctx)
        {
            foreach (var t in _movedTransforms)
            {
                if (t == null)
                    continue;

                if (t.parent != null)
                    _movedParents.Add(t.parent);
                // A root outside any loaded scene (e.g. a prefab asset) has no siblings.
                else if (t.gameObject.scene.isLoaded)
                    _movedScenes.Add(t.gameObject.scene);
            }

            foreach (var parent in _movedParents)
            {
                try
                {
                    var siblingIndex = 0;
                    for (var i = 0; i < parent.childCount; i++)
                        UpdateSiblingIndex(parent.GetChild(i), ref siblingIndex, ctx);
                }
                catch (Exception e)
                {
                    ModuleFaults.ReportObjectFailure(this, nameof(UpdateMovedSiblingIndices), e);
                }
            }

            foreach (var scene in _movedScenes)
            {
                try
                {
                    scene.GetRootGameObjects(_roots);
                    var siblingIndex = 0;
                    foreach (var root in _roots)
                        UpdateSiblingIndex(root.transform, ref siblingIndex, ctx);
                }
                catch (Exception e)
                {
                    ModuleFaults.ReportObjectFailure(this, nameof(UpdateMovedSiblingIndices), e);
                }
            }

            _movedTransforms.Clear();
            _movedParents.Clear();
            _movedScenes.Clear();
        }

        private void UpdateSiblingIndex(UnityEngine.Transform t, ref int siblingIndex, RecorderContext ctx)
        {
            var id = t.GetInstanceID();
            if (!_replayedTransforms.Contains(id))
                return;

            // Absent from the recorded transforms when stopped without being destroyed.
            if (_movedTransforms.Contains(t) &&
                TryGetRecordedObjectIndex(ctx.SafeRefProvider.GetOrCreateComponentSafeRef(t).Identifier, out var idx))
            {
                var state = _alignedStates[idx];
                state.SiblingIndex = siblingIndex;
                state.SiblingIndexDirty = true;
                _alignedStates[idx] = state;
            }

            siblingIndex++;
        }

        protected override void OnStopRecording(RecorderContext ctx)
        {
            base.OnStopRecording(ctx);
            _warnedReplacedTransforms.Clear();
            _nCreatedInFrame = 0;
            _nDestroyedInFrame = 0;
            _replayedTransforms.Clear();
            _movedTransforms.Clear();
        }

        // Every transform marked created again is marked moved: all indices are read again, after
        // BeforeCollectFrameData ran.
        protected override void OnKeyframe(RecorderContext ctx)
        {
            base.OnKeyframe(ctx);
            UpdateMovedSiblingIndices(ctx);
        }

        protected override void BeforeCollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            base.BeforeCollectFrameData(frameInfo, ctx);
            UpdateMovedSiblingIndices(ctx);

            _transformPositionStateUpdater.UpdatePositionStates(_alignedStates, _transformAccessArray, _invalidIndices);

            // Every destroyed GameObject has a destroyed transform: one destroyed without the hooks seeing it is still
            // recorded, in every module. Noticed here for free, for all of them at once.
            while (_invalidIndices.TryDequeue(out var invalidIndex))
            {
                if (!IsStoppingRecordingObject(RecordedComponents[invalidIndex].Identifier))
                    ctx.RequestDestroyedObjectsSweep();
            }
        }

        protected override TransformFrameData CollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            var nRecorded = RecordedComponents.Count;
            var updateSamples = new NativeList<TransformUpdate>(nRecorded, Allocator.Persistent);
            var createSamples = new NativeList<TransformCreate>(_nCreatedInFrame, Allocator.Persistent);
            var destroySamples = new NativeList<TransformDestroy>(_nDestroyedInFrame, Allocator.Persistent);

            new SampleProducerJob
            {
                AlignedStates = _alignedStates.AsArray(),
                UpdateSamples = updateSamples.AsParallelWriter(),
                CreateSamples = createSamples.AsParallelWriter(),
                DestroySamples = destroySamples.AsParallelWriter()
            }.RunBatch(_alignedStates.Length);

            return new TransformFrameData(updateSamples, createSamples, destroySamples);
        }
        
        protected override void AfterCollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            base.AfterCollectFrameData(frameInfo, ctx);
            _nCreatedInFrame = 0;
            _nDestroyedInFrame = 0;
        }
    }
}