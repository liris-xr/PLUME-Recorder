using System.Collections.Generic;
using PLUME.Base.Hooks;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Sample.Unity.UI;
using UnityEngine.Scripting;
using RectTransformSafeRef = PLUME.Core.Object.SafeRef.IComponentSafeRef<UnityEngine.RectTransform>;
using static PLUME.Core.Utils.SampleUtils;
using Vector2 = UnityEngine.Vector2;

namespace PLUME.Base.Module.Unity.UI.RectTransform
{
    /// <summary>
    /// Records the layout of RectTransforms. Their position, rotation, scale and hierarchy are recorded by the
    /// transform module, as for any other transform.
    /// </summary>
    [Preserve]
    public class RectTransformRecorderModule : ComponentRecorderModule<UnityEngine.RectTransform, RectTransformFrameData>
    {
        private readonly Dictionary<RectTransformSafeRef, RectTransformCreate> _createSamples = new();
        private readonly Dictionary<RectTransformSafeRef, RectTransformDestroy> _destroySamples = new();
        private readonly Dictionary<RectTransformSafeRef, RectTransformUpdate> _updateSamples = new();

        // Last recorded state of each RectTransform, compared every frame to record only what changed. Besides the
        // layout, the hierarchy state is checked: Unity's UI package cannot be hooked, since the hooks reference it,
        // and it changes its own objects. It activates them (e.g. a ScrollRect hiding its scrollbar), creates them (e.g.
        // a dropdown's list and blocker, an input field's caret) and adds components to them.
        // Stored at each object's index, so that the frame loop reads and writes it without any lookup.
        private readonly RecordedObjectStates<State> _states;

        public RectTransformRecorderModule()
        {
            _states = CreateObjectStates<State>();
        }

        protected override void OnStartRecordingObject(RectTransformSafeRef objSafeRef, RecorderContext ctx)
        {
            base.OnStartRecordingObject(objSafeRef, ctx);

            if (TryGetRecordedObjectIndex(objSafeRef.Identifier, out var index))
                _states[index] = new State(objSafeRef.Component, objSafeRef.Component.gameObject);
        }

        protected override void OnObjectMarkedCreated(RectTransformSafeRef objSafeRef, RecorderContext ctx)
        {
            base.OnObjectMarkedCreated(objSafeRef, ctx);

            var layout = new Layout(objSafeRef.Component);
            var updateSample = GetOrCreateUpdateSample(objSafeRef);
            updateSample.AnchorMin = layout.AnchorMin.ToPayload();
            updateSample.AnchorMax = layout.AnchorMax.ToPayload();
            updateSample.Pivot = layout.Pivot.ToPayload();
            updateSample.SizeDelta = layout.SizeDelta.ToPayload();
            updateSample.AnchoredPosition = layout.AnchoredPosition.ToPayload();
            _createSamples[objSafeRef] = new RectTransformCreate { Component = GetComponentIdentifierPayload(objSafeRef) };
        }

        protected override void OnObjectMarkedDestroyed(RectTransformSafeRef objSafeRef, RecorderContext ctx)
        {
            base.OnObjectMarkedDestroyed(objSafeRef, ctx);
            _destroySamples[objSafeRef] = new RectTransformDestroy { Component = GetComponentIdentifierPayload(objSafeRef) };
        }

        protected override void OnStopRecording(RecorderContext ctx)
        {
            base.OnStopRecording(ctx);
            _createSamples.Clear();
            _destroySamples.Clear();
            _updateSamples.Clear();
        }

        private RectTransformUpdate GetOrCreateUpdateSample(RectTransformSafeRef objSafeRef)
        {
            if (_updateSamples.TryGetValue(objSafeRef, out var sample))
                return sample;
            sample = new RectTransformUpdate { Component = GetComponentIdentifierPayload(objSafeRef) };
            _updateSamples[objSafeRef] = sample;
            return sample;
        }

        // Before the frame data is collected, so that the other modules record the hierarchy changes in this frame.
        protected override void BeforeCollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            base.BeforeCollectFrameData(frameInfo, ctx);

            // Objects found here start being recorded, and are appended to the list: they are checked in this loop too.
            // ReSharper disable once ForCanBeConvertedToForeach
            for (var i = 0; i < RecordedComponents.Count; i++)
            {
                var objSafeRef = RecordedComponents[i];
                var rectTransform = objSafeRef.Component;

                // Destroyed in this frame, not removed yet.
                if (rectTransform == null)
                    continue;

                ref var last = ref _states[i];

                // No previous state (should not happen): the layout is recorded in full rather than failing the module.
                var hasLast = last.GameObject is not null;
                var state = new State(rectTransform, hasLast ? last.GameObject : rectTransform.gameObject);

                if (hasLast && state.Equals(last))
                    continue;

                if (!hasLast || !state.Layout.Equals(last.Layout))
                    RecordLayoutChanges(objSafeRef, hasLast, last.Layout, state.Layout);

                if (hasLast)
                    NotifyHierarchyChanges(rectTransform, last, state);

                last = state;
            }
        }

        private void RecordLayoutChanges(RectTransformSafeRef objSafeRef, bool hasLast, in Layout last, in Layout layout)
        {
            var updateSample = GetOrCreateUpdateSample(objSafeRef);
            if (!hasLast || layout.AnchorMin != last.AnchorMin)
                updateSample.AnchorMin = layout.AnchorMin.ToPayload();
            if (!hasLast || layout.AnchorMax != last.AnchorMax)
                updateSample.AnchorMax = layout.AnchorMax.ToPayload();
            if (!hasLast || layout.Pivot != last.Pivot)
                updateSample.Pivot = layout.Pivot.ToPayload();
            if (!hasLast || layout.SizeDelta != last.SizeDelta)
                updateSample.SizeDelta = layout.SizeDelta.ToPayload();
            if (!hasLast || layout.AnchoredPosition != last.AnchoredPosition)
                updateSample.AnchoredPosition = layout.AnchoredPosition.ToPayload();
        }

        // Changes made through hooked calls are notified again here: notifying a recorded object as created, or an
        // unchanged active state, records nothing new.
        private static void NotifyHierarchyChanges(UnityEngine.RectTransform rectTransform, in State last, in State state)
        {
            var go = state.GameObject;

            if (state.ActiveSelf != last.ActiveSelf)
                GameObjectHooks.NotifyActiveChanged(go, state.ActiveSelf);

            if (state.ComponentCount != last.ComponentCount)
                ObjectHooks.NotifyInstantiated(go);

            if (state.ChildCount != last.ChildCount)
            {
                for (var c = 0; c < rectTransform.childCount; c++)
                    ObjectHooks.NotifyInstantiated(rectTransform.GetChild(c).gameObject);
            }
        }

        protected override RectTransformFrameData CollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            var frameData = RectTransformFrameData.Pool.Get();
            frameData.AddCreateSamples(_createSamples.Values);
            frameData.AddDestroySamples(_destroySamples.Values);
            frameData.AddUpdateSamples(_updateSamples.Values);
            return frameData;
        }

        protected override void AfterCollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            base.AfterCollectFrameData(frameInfo, ctx);
            _createSamples.Clear();
            _destroySamples.Clear();
            _updateSamples.Clear();
        }

        private readonly struct State
        {
            // Cached: a component's GameObject never changes, and reading it is a native call.
            public readonly UnityEngine.GameObject GameObject;
            public readonly Layout Layout;
            public readonly bool ActiveSelf;
            public readonly int ChildCount;
            public readonly int ComponentCount;

            public State(UnityEngine.RectTransform rectTransform, UnityEngine.GameObject go)
            {
                GameObject = go;
                Layout = new Layout(rectTransform);
                ActiveSelf = go.activeSelf;
                ChildCount = rectTransform.childCount;
                ComponentCount = go.GetComponentCount();
            }

            public bool Equals(in State other) => ActiveSelf == other.ActiveSelf && ChildCount == other.ChildCount &&
                                                  ComponentCount == other.ComponentCount && Layout.Equals(other.Layout);
        }

        private readonly struct Layout
        {
            public readonly Vector2 AnchorMin;
            public readonly Vector2 AnchorMax;
            public readonly Vector2 Pivot;
            public readonly Vector2 SizeDelta;
            public readonly Vector2 AnchoredPosition;

            public Layout(UnityEngine.RectTransform rectTransform)
            {
                AnchorMin = rectTransform.anchorMin;
                AnchorMax = rectTransform.anchorMax;
                Pivot = rectTransform.pivot;
                SizeDelta = rectTransform.sizeDelta;
                AnchoredPosition = rectTransform.anchoredPosition;
            }

            public bool Equals(Layout other) => AnchorMin == other.AnchorMin && AnchorMax == other.AnchorMax &&
                                                Pivot == other.Pivot && SizeDelta == other.SizeDelta &&
                                                AnchoredPosition == other.AnchoredPosition;
        }
    }
}
