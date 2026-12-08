using System.Collections.Generic;
using PLUME.Base.Hooks;
using PLUME.Base.Module.Unity.Common;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Sample.Unity;
using UnityEngine;
using UnityEngine.Scripting;
using static PLUME.Core.Utils.SampleUtils;
using AnimatorSafeRef = PLUME.Core.Object.SafeRef.IComponentSafeRef<UnityEngine.Animator>;

namespace PLUME.Base.Module.Unity.Animators
{
    /// <summary>
    /// Records what animators do, for analysis: their parameters, the current state of their layers and the animation
    /// events their clips reach. What they animate is recorded by the modules of the animated components.
    /// </summary>
    [Preserve]
    public class AnimatorRecorderModule : ComponentRecorderModule<UnityEngine.Animator,
        ComponentFrameData<AnimatorCreate, AnimatorDestroy, AnimatorUpdate, AnimationEventFired>>
    {
        // State entered in the current frame: its events at time 0 are reached.
        private const float EnteredTime = -1e-5f;

        private sealed class AnimatorValues
        {
            public bool? Enabled;
            public RuntimeAnimatorController Controller;
            public float Speed = float.NaN;
            public AnimatorControllerParameter[] Parameters;

            // Doubles hold every int parameter exactly.
            public double[] ParameterValues;
            public int[] LayerStates;
            public float[] LayerWeights;
            public bool HasEvents;

            // Normalized time of the current and next state of each layer at the last poll, by state.
            public int[] TrackedStates;
            public float[] TrackedTimes;

            public bool RecordController;

            // Recorded again in full at the next poll. The tracked times are kept: no event is reached twice.
            public void ResetRecorded()
            {
                Enabled = null;
                RecordController = true;
                Speed = float.NaN;
                if (Parameters == null)
                    return;
                System.Array.Fill(ParameterValues, double.NaN);
                System.Array.Fill(LayerWeights, float.NaN);
            }
        }

        private readonly RecordedObjectStates<AnimatorValues> _values;
        private FrameSamples<AnimatorSafeRef, AnimatorCreate, AnimatorDestroy, AnimatorUpdate, AnimationEventFired>
            _samples;
        private readonly List<AnimatorClipInfo> _clipInfos = new();

        private readonly Dictionary<AnimationClip, AnimationEvent[]> _clipEvents = new();

        public AnimatorRecorderModule()
        {
            _values = CreateObjectStates<AnimatorValues>();
        }

        protected override void OnCreate(RecorderContext ctx)
        {
            base.OnCreate(ctx);
            _samples = new(objSafeRef =>
                new AnimatorUpdate { Component = ctx.GetComponentIdentifierPayload(objSafeRef) });
            Subscribe<AnimatorHooks.OnTriggerSetDelegate>(
                h => AnimatorHooks.OnTriggerSet += h, h => AnimatorHooks.OnTriggerSet -= h,
                (animator, nameHash) => OnTriggerSet(animator, nameHash, ctx));
        }

        protected override void OnStopRecording(RecorderContext ctx)
        {
            base.OnStopRecording(ctx);
            _samples.Clear();
            _clipEvents.Clear();
        }

        protected override void OnObjectMarkedCreated(AnimatorSafeRef objSafeRef, RecorderContext ctx)
        {
            base.OnObjectMarkedCreated(objSafeRef, ctx);
            _samples.Create(objSafeRef,
                new AnimatorCreate { Component = ctx.GetComponentIdentifierPayload(objSafeRef) });

            if (TryGetRecordedObjectIndex(objSafeRef.Identifier, out var index))
                _values[index]?.ResetRecorded();
        }

        protected override void OnObjectMarkedDestroyed(AnimatorSafeRef objSafeRef, RecorderContext ctx)
        {
            base.OnObjectMarkedDestroyed(objSafeRef, ctx);
            _samples.Destroy(objSafeRef,
                new AnimatorDestroy { Component = ctx.GetComponentIdentifierPayload(objSafeRef) });
        }

        // Recorded when set, as the animator usually consumes it before the poll.
        private void OnTriggerSet(UnityEngine.Animator animator, int nameHash, RecorderContext ctx)
        {
            if (!ctx.IsRecordingWith(this))
                return;

            var objSafeRef = ctx.SafeRefProvider.GetOrCreateComponentSafeRef(animator);
            if (!TryGetRecordedObjectIndex(objSafeRef.Identifier, out var index))
                return;

            var values = _values[index];

            // Not polled yet: polled now, so that its first state includes the trigger.
            if (values?.Parameters == null)
            {
                if (animator.isInitialized)
                    Poll(objSafeRef, animator, _values[index] ??= new AnimatorValues(), ctx);
                return;
            }
            for (var p = 0; p < values.Parameters.Length; p++)
            {
                if (values.Parameters[p].nameHash != nameHash || values.ParameterValues[p] == 1)
                    continue;

                values.ParameterValues[p] = 1;
                _samples.Update(objSafeRef).Parameters.Add(new AnimatorParameter
                    { Name = values.Parameters[p].name, BoolValue = true });
            }
        }

        protected override ComponentFrameData<AnimatorCreate, AnimatorDestroy, AnimatorUpdate, AnimationEventFired>
            CollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            var recorded = RecordedComponents;
            for (var i = 0; i < recorded.Count; i++)
            {
                var animator = recorded[i].Component;
                if (animator == null || IsStoppingRecordingObject(recorded[i].Identifier))
                    continue;

                try
                {
                    var values = _values[i] ??= new AnimatorValues();

                    // Recorded while disabled too, unlike the rest of its state, which then stops changing.
                    if (values.Enabled != animator.enabled)
                    {
                        values.Enabled = animator.enabled;
                        _samples.Update(recorded[i]).Enabled = animator.enabled;
                    }

                    if (animator.isActiveAndEnabled && animator.isInitialized)
                        Poll(recorded[i], animator, values, ctx);
                }
                catch (System.Exception e)
                {
                    StopRecordingFailedObject(recorded[i], nameof(Poll), e, ctx);
                }
            }

            var frameData =
                ComponentFrameData<AnimatorCreate, AnimatorDestroy, AnimatorUpdate, AnimationEventFired>.Pool.Get();
            _samples.CopyTo(frameData);
            return frameData;
        }

        protected override void AfterCollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            base.AfterCollectFrameData(frameInfo, ctx);
            _samples.Clear();
        }

        private void Poll(AnimatorSafeRef objSafeRef, UnityEngine.Animator animator, AnimatorValues values,
            RecorderContext ctx)
        {
            AnimatorUpdate GetSample() => _samples.Update(objSafeRef);

            var controller = animator.runtimeAnimatorController;
            if (controller != values.Controller || values.Parameters == null)
            {
                // Without controller (e.g. driven by a timeline), querying them logs warnings.
                var layerCount = controller == null ? 0 : animator.layerCount;
                values.Controller = controller;
                values.Parameters = controller == null
                    ? System.Array.Empty<AnimatorControllerParameter>()
                    : animator.parameters;
                values.ParameterValues = new double[values.Parameters.Length];
                System.Array.Fill(values.ParameterValues, double.NaN);
                values.LayerStates = new int[layerCount];
                values.LayerWeights = new float[layerCount];
                System.Array.Fill(values.LayerWeights, float.NaN);
                values.TrackedStates = new int[layerCount * 2];
                values.TrackedTimes = new float[layerCount * 2];
                values.HasEvents = false;
                if (controller != null)
                    foreach (var clip in controller.animationClips)
                        values.HasEvents |= GetEvents(clip).Length > 0;
                values.RecordController = true;
            }

            if (values.RecordController)
            {
                values.RecordController = false;
                GetSample().Controller = ctx.GetAssetIdentifierPayload(controller);
            }

            if (animator.speed != values.Speed)
            {
                values.Speed = animator.speed;
                GetSample().Speed = values.Speed;
            }

            for (var p = 0; p < values.Parameters.Length; p++)
            {
                var parameter = values.Parameters[p];
                double value = parameter.type switch
                {
                    AnimatorControllerParameterType.Float => animator.GetFloat(parameter.nameHash),
                    AnimatorControllerParameterType.Int => animator.GetInteger(parameter.nameHash),
                    _ => animator.GetBool(parameter.nameHash) ? 1 : 0
                };

                if (value.Equals(values.ParameterValues[p]))
                    continue;

                values.ParameterValues[p] = value;
                GetSample().Parameters.Add(parameter.type switch
                {
                    AnimatorControllerParameterType.Float => new AnimatorParameter
                        { Name = parameter.name, FloatValue = (float)value },
                    AnimatorControllerParameterType.Int => new AnimatorParameter
                        { Name = parameter.name, IntValue = (int)value },
                    _ => new AnimatorParameter { Name = parameter.name, BoolValue = value != 0 }
                });
            }

            for (var layer = 0; layer < values.LayerStates.Length; layer++)
            {
                var current = animator.GetCurrentAnimatorStateInfo(layer);
                var weight = layer == 0 ? 1 : animator.GetLayerWeight(layer);

                if (current.fullPathHash != values.LayerStates[layer] || !weight.Equals(values.LayerWeights[layer]))
                {
                    values.LayerStates[layer] = current.fullPathHash;
                    values.LayerWeights[layer] = weight;
                    animator.GetCurrentAnimatorClipInfo(layer, _clipInfos);
                    GetSample().Layers.Add(new AnimatorLayerState
                    {
                        Layer = layer,
                        StateFullPathHash = current.fullPathHash,
                        Clip = GetDominantClipName(_clipInfos),
                        Weight = weight
                    });
                }

                if (values.HasEvents)
                    RecordReachedEvents(objSafeRef, animator, values, layer, current, ctx);
            }
        }

        // shortcut: a state entered this frame is assumed to start at time 0, so with a transition offset the events
        // before it are reported too; upgrade by stepping back by the animator's delta time if that matters.
        private static float GetTrackedTime(AnimatorValues values, int layer, in AnimatorStateInfo state)
        {
            for (var slot = layer * 2; slot < layer * 2 + 2; slot++)
            {
                // A replayed state (Play, self transition) restarts.
                if (values.TrackedStates[slot] == state.fullPathHash &&
                    values.TrackedTimes[slot] <= state.normalizedTime)
                    return values.TrackedTimes[slot];
            }

            return EnteredTime;
        }

        private static string GetDominantClipName(List<AnimatorClipInfo> clipInfos)
        {
            AnimationClip clip = null;
            var weight = 0f;
            foreach (var clipInfo in clipInfos)
            {
                if (clipInfo.clip == null || clipInfo.weight <= weight)
                    continue;
                clip = clipInfo.clip;
                weight = clipInfo.weight;
            }

            return clip == null ? "" : clip.name;
        }

        // Events reached since the last poll by the current and next state of the layer, as the animator fires them.
        private void RecordReachedEvents(AnimatorSafeRef objSafeRef, UnityEngine.Animator animator,
            AnimatorValues values, int layer, in AnimatorStateInfo current, RecorderContext ctx)
        {
            var hasNext = animator.IsInTransition(layer);
            var next = hasNext ? animator.GetNextAnimatorStateInfo(layer) : default;

            animator.GetCurrentAnimatorClipInfo(layer, _clipInfos);
            RecordReachedEvents(objSafeRef, GetTrackedTime(values, layer, current), current.normalizedTime, ctx);
            if (hasNext)
            {
                animator.GetNextAnimatorClipInfo(layer, _clipInfos);
                RecordReachedEvents(objSafeRef, GetTrackedTime(values, layer, next), next.normalizedTime, ctx);
            }

            values.TrackedStates[layer * 2] = current.fullPathHash;
            values.TrackedTimes[layer * 2] = current.normalizedTime;
            values.TrackedStates[layer * 2 + 1] = next.fullPathHash;
            values.TrackedTimes[layer * 2 + 1] = next.normalizedTime;
        }

        // Events of the clips in _clipInfos between two normalized times of the state playing them.
        private void RecordReachedEvents(AnimatorSafeRef objSafeRef, float previousTime, float currentTime,
            RecorderContext ctx)
        {
            if (currentTime <= previousTime)
                return;

            foreach (var clipInfo in _clipInfos)
            {
                var clip = clipInfo.clip;
                if (clip == null || clipInfo.weight <= 0 || clip.length <= 0)
                    continue;

                var events = GetEvents(clip);
                foreach (var animationEvent in events)
                {
                    var eventTime = animationEvent.time / clip.length;

                    // Number of times the (possibly looping) playback went past the event.
                    var reached = clip.isLooping
                        ? Mathf.FloorToInt(currentTime - eventTime) - Mathf.FloorToInt(previousTime - eventTime)
                        : previousTime < eventTime && eventTime <= currentTime ? 1 : 0;

                    for (var n = 0; n < reached; n++)
                        _samples.Event(ToPayload(objSafeRef, clip, animationEvent, ctx));
                }
            }
        }

        // AnimationClip.events returns a copy.
        private AnimationEvent[] GetEvents(AnimationClip clip)
        {
            if (!_clipEvents.TryGetValue(clip, out var events))
                _clipEvents[clip] = events = clip.events;
            return events;
        }

        private static AnimationEventFired ToPayload(AnimatorSafeRef objSafeRef, AnimationClip clip,
            AnimationEvent animationEvent, RecorderContext ctx) => new()
        {
            Component = ctx.GetComponentIdentifierPayload(objSafeRef),
            FunctionName = animationEvent.functionName ?? "",
            Clip = clip.name,
            Time = animationEvent.time,
            StringParameter = animationEvent.stringParameter ?? "",
            FloatParameter = animationEvent.floatParameter,
            IntParameter = animationEvent.intParameter,
            ObjectReferenceParameter = animationEvent.objectReferenceParameter == null
                ? null
                : ctx.GetAssetIdentifierPayload(animationEvent.objectReferenceParameter)
        };
    }
}
