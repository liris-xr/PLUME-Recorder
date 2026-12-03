using System.Collections.Generic;
using Google.Protobuf.WellKnownTypes;
using PLUME.Base.Hooks;
using PLUME.Base.Module.Unity.Common;
using PLUME.Core.Object.SafeRef;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Sample.Unity;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Scripting;
using static PLUME.Core.Utils.SampleUtils;
using GameObjectIdentifier = PLUME.Sample.ProtoBurst.Unity.GameObjectIdentifier;
using GameObjectFrameData = PLUME.Base.Module.Unity.Common.ComponentFrameData<PLUME.Sample.Unity.GameObjectCreate,
    PLUME.Sample.Unity.GameObjectDestroy, PLUME.Sample.Unity.GameObjectUpdate, Google.Protobuf.WellKnownTypes.Empty>;

namespace PLUME.Base.Module.Unity.GameObject
{
    [Preserve]
    public class GameObjectRecorderModule : ObjectRecorderModule<GameObjectIdentifier,
        GameObjectSafeRef, GameObjectFrameData>
    {
        private readonly FrameSamples<GameObjectSafeRef, GameObjectCreate, GameObjectDestroy, GameObjectUpdate, Empty>
            _samples = new(objSafeRef => new GameObjectUpdate { Id = GetGameObjectIdentifierPayload(objSafeRef) });

        // Animation activates game objects without notification: those under an animator are polled.
        private readonly RecordedObjectStates<Behaviour> _animators;
        private readonly RecordedObjectStates<bool> _active;

        // Handle of the scene recorded for each object, which children change with their parent.
        private readonly RecordedObjectStates<int> _sceneHandles;

        private readonly List<UnityEngine.Transform> _hierarchy = new();
        private readonly List<GameObjectSafeRef> _createdByHook = new();

        public GameObjectRecorderModule()
        {
            _animators = CreateObjectStates<Behaviour>();
            _active = CreateObjectStates<bool>();
            _sceneHandles = CreateObjectStates<int>();
        }

        protected override void OnCreate(RecorderContext ctx)
        {
            base.OnCreate(ctx);
            Subscribe<GameObjectHooks.OnCreatedDelegate>(
                h => GameObjectHooks.OnCreated += h, h => GameObjectHooks.OnCreated -= h,
                go => OnCreated(go, ctx));
            Subscribe<GameObjectHooks.OnComponentAddedDelegate>(
                h => GameObjectHooks.OnComponentAdded += h, h => GameObjectHooks.OnComponentAdded -= h,
                (_, component) =>
                {
                    if (ctx.IsRecordingWith(this))
                        AnimatedComponents.AssignAddedAnimator(component, RecordedObjects, _animators);
                });
            Subscribe<TransformHooks.OnParentChangedDelegate>(
                h => TransformHooks.OnParentChanged += h, h => TransformHooks.OnParentChanged -= h,
                (t, _) => OnParentChanged(t, ctx));
            Subscribe<GameObjectHooks.OnActiveChangedDelegate>(
                h => GameObjectHooks.OnActiveChanged += h, h => GameObjectHooks.OnActiveChanged -= h,
                (go, _) => OnActiveChanged(go, ctx));
            Subscribe<GameObjectHooks.OnTagChangedDelegate>(
                h => GameObjectHooks.OnTagChanged += h, h => GameObjectHooks.OnTagChanged -= h,
                (go, tag) => OnTagChanged(go, tag, ctx));
            Subscribe<ObjectHooks.OnNameChangedDelegate>(
                h => ObjectHooks.OnNameChanged += h, h => ObjectHooks.OnNameChanged -= h,
                (obj, name) => OnNameChanged(obj, name, ctx));
            Subscribe<ObjectHooks.OnBeforeDestroyDelegate>(
                h => ObjectHooks.OnBeforeDestroyed += h, h => ObjectHooks.OnBeforeDestroyed -= h,
                (obj, _) => OnBeforeDestroyed(obj, ctx));
            Subscribe<SceneManagerHooks.OnGameObjectMovedToSceneDelegate>(
                h => SceneManagerHooks.OnGameObjectMovedToScene += h,
                h => SceneManagerHooks.OnGameObjectMovedToScene -= h,
                (go, _, scene) => OnMoveGameObjectToScene(go, scene, ctx));
        }

        protected override void OnObjectMarkedCreated(GameObjectSafeRef objSafeRef, RecorderContext ctx)
        {
            base.OnObjectMarkedCreated(objSafeRef, ctx);

            _samples.Create(objSafeRef, new GameObjectCreate { Id = GetGameObjectIdentifierPayload(objSafeRef) });

            var updateSample = _samples.Update(objSafeRef);
            updateSample.Active = objSafeRef.GameObject.activeSelf;
            updateSample.Name = objSafeRef.GameObject.name;
            updateSample.Layer = objSafeRef.GameObject.layer;
            updateSample.Tag = objSafeRef.GameObject.tag;
            updateSample.Scene = GetSceneIdentifierPayload(objSafeRef.GameObject.scene);
        }

        protected override void OnObjectMarkedDestroyed(GameObjectSafeRef objSafeRef, RecorderContext ctx)
        {
            base.OnObjectMarkedDestroyed(objSafeRef, ctx);
            _samples.Destroy(objSafeRef, new GameObjectDestroy { Id = GetGameObjectIdentifierPayload(objSafeRef) });
        }

        private void OnMoveGameObjectToScene(UnityEngine.GameObject go, UnityEngine.SceneManagement.Scene scene,
            RecorderContext ctx)
        {
            if (!ctx.IsRecordingWith(this))
                return;

            go.GetComponentsInChildren(true, _hierarchy);
            foreach (var t in _hierarchy)
            {
                var objSafeRef = ctx.SafeRefProvider.GetOrCreateGameObjectSafeRef(t.gameObject);
                if (!IsRecordingObject(objSafeRef) ||
                    !TryGetRecordedObjectIndex(objSafeRef.Identifier, out var index) ||
                    _sceneHandles[index] == scene.handle)
                    continue;

                _sceneHandles[index] = scene.handle;
                _samples.Update(objSafeRef).Scene = GetSceneIdentifierPayload(scene);
            }

            _hierarchy.Clear();
        }

        // Moved under another hierarchy: the animator above the moved objects may have changed.
        private void OnParentChanged(UnityEngine.Transform moved, RecorderContext ctx)
        {
            if (!ctx.IsRecordingWith(this))
                return;

            moved.GetComponentsInChildren(true, _hierarchy);
            foreach (var t in _hierarchy)
            {
                var objSafeRef = ctx.SafeRefProvider.GetOrCreateGameObjectSafeRef(t.gameObject);
                if (TryGetRecordedObjectIndex(objSafeRef.Identifier, out var index))
                    _animators[index] = AnimatedComponents.FindAnimator(t);
            }

            _hierarchy.Clear();
        }

        protected override void OnStartRecordingObject(GameObjectSafeRef objSafeRef, RecorderContext ctx)
        {
            base.OnStartRecordingObject(objSafeRef, ctx);

            if (!TryGetRecordedObjectIndex(objSafeRef.Identifier, out var index))
                return;

            var go = objSafeRef.GameObject;
            _animators[index] = AnimatedComponents.FindAnimator(go.transform);
            _active[index] = go.activeSelf;
            _sceneHandles[index] = go.scene.handle;
        }

        private void OnActiveChanged(UnityEngine.GameObject go, RecorderContext ctx)
        {
            if (!TryGetRecorded(go, ctx, out var objSafeRef) ||
                !TryGetRecordedObjectIndex(objSafeRef.Identifier, out var index))
                return;

            // The animator poll compares with it: recorded once, whoever changed it.
            _active[index] = go.activeSelf;
            _samples.Update(objSafeRef).Active = go.activeSelf;
        }

        private void OnCreated(UnityEngine.GameObject go, RecorderContext ctx)
        {
            if (!ctx.IsRecordingWith(this))
                return;

            var objSafeRef = ctx.SafeRefProvider.GetOrCreateGameObjectSafeRef(go);

            if (IsRecordingObject(objSafeRef))
                return;

            if (StartRecordingObject(objSafeRef, true, ctx))
                _createdByHook.Add(objSafeRef);
        }

        private void OnTagChanged(UnityEngine.GameObject go, string tag, RecorderContext ctx)
        {
            if (TryGetRecorded(go, ctx, out var objSafeRef))
                _samples.Update(objSafeRef).Tag = tag;
        }

        private void OnNameChanged(Object obj, string name, RecorderContext ctx)
        {
            if (obj is UnityEngine.GameObject go && TryGetRecorded(go, ctx, out var objSafeRef))
                _samples.Update(objSafeRef).Name = name;
        }

        private void OnBeforeDestroyed(Object obj, RecorderContext ctx)
        {
            if (obj is UnityEngine.GameObject go && TryGetRecorded(go, ctx, out var objSafeRef))
                StopRecordingObject(objSafeRef, true, ctx);
        }

        // For event handlers: whether this module records the game object, and its safe ref.
        private bool TryGetRecorded(UnityEngine.GameObject go, RecorderContext ctx, out GameObjectSafeRef objSafeRef)
        {
            objSafeRef = ctx.IsRecordingWith(this) ? ctx.SafeRefProvider.GetOrCreateGameObjectSafeRef(go) : null;
            return objSafeRef != null && IsRecordingObject(objSafeRef);
        }

        protected override GameObjectFrameData CollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            var recorded = RecordedObjects;
            var animating = new AnimatedComponents.AnimatingQuery();
            for (var i = 0; i < recorded.Count; i++)
            {
                if (!animating.IsAnimating(_animators[i]) || IsStoppingRecordingObject(recorded[i].Identifier))
                    continue;

                var go = recorded[i].GameObject;
                if (go == null || go.activeSelf == _active[i])
                    continue;

                _active[i] = go.activeSelf;
                _samples.Update(recorded[i]).Active = _active[i];
            }

            var frameData = GameObjectFrameData.Pool.Get();
            _samples.CopyTo(frameData);
            return frameData;
        }

        protected override void BeforeCollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            // Hidden objects (e.g. HDRP's default light data) belong to the engine, not to the scene: scene scans skip
            // them, but the creation hook runs before their creator hides them. Created and stopped in the same
            // recorded frame, they leave no sample.
            foreach (var objSafeRef in _createdByHook)
            {
                var go = objSafeRef.GameObject;
                if (go != null && (go.hideFlags & HideFlags.DontSave) != 0)
                    ctx.StopRecordingGameObjectInternal(go);
            }

            _createdByHook.Clear();
            base.BeforeCollectFrameData(frameInfo, ctx);
        }

        protected override void OnStopRecording(RecorderContext ctx)
        {
            base.OnStopRecording(ctx);
            _samples.Clear();
            _createdByHook.Clear();
        }

        protected override void AfterCollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            base.AfterCollectFrameData(frameInfo, ctx);
            _samples.Clear();
        }
    }
}