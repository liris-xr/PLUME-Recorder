using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using PLUME.Base.Hooks;
using PLUME.Core;
using PLUME.Core.Object.SafeRef;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module.Frame;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Rendering;
using UnityEngine.Scripting;
#if VFX_ENABLED
using UnityEngine.VFX;
#endif
using Object = UnityEngine.Object;

namespace PLUME.Base.Module.Unity.Events
{
    /// <summary>
    /// Records the state changes made by UnityEvent listeners configured in the inspector (e.g. a button calling
    /// GameObject.SetActive). Unity invokes them by reflection from its own code, which no hook can rewrite, so they
    /// would otherwise be missing from the record. Runtime listeners run after the inspector ones: a listener added
    /// to each event raises, once the event has fired, the hook notification of every hooked method it called.
    /// </summary>
    [Preserve]
    public class UnityEventRecorderModule : ComponentRecorderModule<MonoBehaviour, UnityEventRecorderModule.NoFrameData>
    {
        private const BindingFlags EventFieldFlags =
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        private delegate Action Subscriber(UnityEventBase unityEvent, Action onInvoked);

        // Per component type: its UnityEvent fields. Per event type: how to add a listener of the right signature.
        private static readonly Dictionary<Type, EventField[]> EventFieldsByType = new();
        private static readonly Dictionary<Type, Subscriber> SubscribersByEventType = new();

        private readonly Dictionary<IComponentSafeRef<MonoBehaviour>, List<Action>> _unsubscribers = new();

        // The component of each subscribed event, to subscribe again after the application removed every listener.
        private readonly Dictionary<UnityEventBase, IComponentSafeRef<MonoBehaviour>> _owners = new();

        protected override void OnCreate(RecorderContext ctx)
        {
            base.OnCreate(ctx);
            UnityEventHooks.OnAllListenersRemoved += unityEvent => OnAllListenersRemoved(unityEvent, ctx);
        }

        protected override void OnStartRecordingObject(IComponentSafeRef<MonoBehaviour> objSafeRef,
            RecorderContext ctx)
        {
            base.OnStartRecordingObject(objSafeRef, ctx);

            var component = objSafeRef.Component;
            List<Action> unsubscribers = null;

            foreach (var eventField in GetEventFields(component.GetType()))
            {
                var field = eventField.Field;

                // One event that cannot be subscribed to leaves the others recorded.
                try
                {
                    foreach (var unityEvent in eventField.GetEvents(component))
                    {
                        // Without inspector listeners, the event has nothing to record.
                        if (unityEvent.GetPersistentEventCount() == 0)
                            continue;

                        var subscriber = GetSubscriber(unityEvent.GetType());
                        if (subscriber == null)
                            continue;

                        unsubscribers ??= new List<Action>();
                        unsubscribers.Add(Subscribe(subscriber, unityEvent, objSafeRef, ctx));
                    }
                }
                catch (Exception e)
                {
                    ErrorReporter.Report($"{nameof(UnityEventRecorderModule)}.{field.DeclaringType}.{field.Name}",
                        $"Failed to subscribe to the UnityEvent {field.DeclaringType}.{field.Name}: the changes its " +
                        "inspector listeners make are not recorded.", e);
                }
            }

            if (unsubscribers != null)
                _unsubscribers[objSafeRef] = unsubscribers;
        }

        private Action Subscribe(Subscriber subscriber, UnityEventBase unityEvent,
            IComponentSafeRef<MonoBehaviour> owner, RecorderContext ctx)
        {
            var unsubscribe = subscriber(unityEvent, () => OnEventInvoked(unityEvent, ctx));
            _owners[unityEvent] = owner;
            return () =>
            {
                unsubscribe();
                _owners.Remove(unityEvent);
            };
        }

        private void OnAllListenersRemoved(UnityEventBase unityEvent, RecorderContext ctx)
        {
            if (!ctx.IsRecordingWith(this) || !_owners.TryGetValue(unityEvent, out var owner))
                return;

            _unsubscribers[owner].Add(Subscribe(GetSubscriber(unityEvent.GetType()), unityEvent, owner, ctx));
        }

        protected override void OnStopRecordingObject(IComponentSafeRef<MonoBehaviour> objSafeRef,
            RecorderContext ctx)
        {
            base.OnStopRecordingObject(objSafeRef, ctx);

            if (!_unsubscribers.Remove(objSafeRef, out var unsubscribers))
                return;

            foreach (var unsubscribe in unsubscribers)
                unsubscribe();
        }

        protected override void OnStopRecording(RecorderContext ctx)
        {
            base.OnStopRecording(ctx);

            foreach (var unsubscribers in _unsubscribers.Values)
                foreach (var unsubscribe in unsubscribers)
                    unsubscribe();

            _unsubscribers.Clear();
        }

        protected override NoFrameData CollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            return null;
        }

        private void OnEventInvoked(UnityEventBase unityEvent, RecorderContext ctx)
        {
            if (!ctx.IsRecordingWith(this))
                return;

            // Called from the application's event invocation: never let a failure escape into it.
            try
            {
                for (var i = 0; i < unityEvent.GetPersistentEventCount(); i++)
                {
                    if (unityEvent.GetPersistentListenerState(i) == UnityEventCallState.Off)
                        continue;

                    var target = unityEvent.GetPersistentTarget(i);
                    if (target == null)
                        continue;

                    NotifyStateChange(target, unityEvent.GetPersistentMethodName(i));
                    // The call may have changed a component recorded only when notified of its changes.
                    ChangeHooks.NotifyChanged(target);
                }
            }
            catch (Exception e)
            {
                ErrorReporter.Report($"{nameof(UnityEventRecorderModule)}.{nameof(OnEventInvoked)}",
                    "Failed to record the changes made by a UnityEvent. The application is not affected.", e);
            }
        }

        /// <summary>
        /// Raises the hook notification matching an inspector call, with the target's current state. Only the
        /// hooked methods an inspector can call are listed: instance methods taking at most one argument.
        /// </summary>
        private static void NotifyStateChange(Object target, string methodName)
        {
            switch (target)
            {
                case UnityEngine.GameObject go when methodName == nameof(UnityEngine.GameObject.SetActive):
                    GameObjectHooks.NotifyActiveChanged(go, go.activeSelf);
                    return;
                case UnityEngine.GameObject go when methodName == "set_tag":
                    GameObjectHooks.NotifyTagChanged(go, go.tag);
                    return;
                case UnityEngine.Transform t when methodName is nameof(UnityEngine.Transform.SetParent) or "set_parent":
                    TransformHooks.NotifyParentChanged(t, t.parent);
                    return;
                case UnityEngine.Transform t when methodName is nameof(UnityEngine.Transform.SetSiblingIndex)
                    or nameof(UnityEngine.Transform.SetAsFirstSibling) or nameof(UnityEngine.Transform.SetAsLastSibling):
                    TransformHooks.NotifySiblingIndexChanged(t, t.GetSiblingIndex());
                    return;
                // The trigger set is not exposed: every trigger still set was set by this event or earlier in the
                // frame, both before the animator consumes them.
                case Animator animator when methodName == nameof(Animator.SetTrigger):
                    foreach (var parameter in animator.parameters)
                    {
                        if (parameter.type == AnimatorControllerParameterType.Trigger &&
                            animator.GetBool(parameter.nameHash))
                            AnimatorHooks.NotifyTriggerSet(animator, parameter.nameHash);
                    }

                    return;
                case AudioSource source when methodName is nameof(AudioSource.Play) or nameof(AudioSource.Stop)
                    or nameof(AudioSource.Pause) or nameof(AudioSource.UnPause):
                    AudioSourceHooks.NotifyCommand(source, Enum.Parse<AudioSourceHooks.Command>(methodName));
                    return;
                case UnityEngine.SkinnedMeshRenderer skinnedMeshRenderer when methodName == "set_rootBone":
                    SkinnedMeshRendererHooks.NotifyRootBoneChanged(skinnedMeshRenderer, skinnedMeshRenderer.rootBone);
                    return;
                case UnityEngine.LineRenderer lineRenderer when methodName == "set_widthMultiplier":
                    LineRendererHooks.NotifyWidthMultiplierChanged(lineRenderer, lineRenderer.widthMultiplier);
                    return;
                case UnityEngine.Renderer renderer when methodName == "set_enabled":
                    RendererHooks.NotifyEnabledChanged(renderer, renderer.enabled);
                    return;
                // Reading material/mesh would instantiate a copy: the shared value is the one just assigned.
                case UnityEngine.Renderer renderer when methodName == "set_material":
                    RendererHooks.NotifyMaterialChanged(renderer, renderer.sharedMaterial);
                    return;
                case UnityEngine.Renderer renderer when methodName == "set_sharedMaterial":
                    RendererHooks.NotifySharedMaterialChanged(renderer, renderer.sharedMaterial);
                    return;
                case Material material when methodName == "set_mainTexture":
                    MaterialHooks.NotifyPropertyChanged(material,
                        MaterialHooks.GetMainPropertyId(material, ShaderPropertyFlags.MainTexture, "_MainTex"));
                    return;
                case Material material when methodName is "set_shader" or "set_renderQueue":
                    MaterialHooks.NotifyShaderOrRenderQueueChanged(material);
                    return;
#if PARTICLE_SYSTEM_ENABLED
                // Clear(bool) is assumed to clear the children too, as its argument is not exposed.
                case ParticleSystem system when methodName == nameof(ParticleSystem.Clear):
                    ParticleSystemHooks.NotifyCleared(system, true);
                    return;
#endif
#if VFX_ENABLED
                case VisualEffect effect when methodName == nameof(VisualEffect.Play):
                    VisualEffectHooks.NotifyEvent(effect, VisualEffectAsset.PlayEventName);
                    return;
                case VisualEffect effect when methodName == nameof(VisualEffect.Stop):
                    VisualEffectHooks.NotifyEvent(effect, VisualEffectAsset.StopEventName);
                    return;
                case VisualEffect effect when methodName == nameof(VisualEffect.Reinit):
                    VisualEffectHooks.NotifyReinit(effect);
                    return;
#endif
                case UnityEngine.MeshFilter meshFilter when methodName == "set_mesh":
                    MeshFilterHooks.NotifyMeshChanged(meshFilter, meshFilter.sharedMesh);
                    return;
                case UnityEngine.MeshFilter meshFilter when methodName == "set_sharedMesh":
                    MeshFilterHooks.NotifySharedMeshChanged(meshFilter, meshFilter.sharedMesh);
                    return;
                case not null when methodName == "set_name":
                    ObjectHooks.NotifyNameChanged(target, target.name);
                    return;
            }
        }

        // UnityEvent fields, and lists or arrays of elements with UnityEvent fields (e.g. EventTrigger's triggers).
        // Events nested deeper are not recorded.
        private static EventField[] GetEventFields(Type componentType)
        {
            if (EventFieldsByType.TryGetValue(componentType, out var fields))
                return fields;

            var eventFields = new List<EventField>();
            for (var type = componentType; type != null && type != typeof(MonoBehaviour); type = type.BaseType)
            {
                foreach (var field in type.GetFields(EventFieldFlags))
                {
                    if (typeof(UnityEventBase).IsAssignableFrom(field.FieldType))
                    {
                        eventFields.Add(new EventField(field, null));
                        continue;
                    }

                    var elementType = GetListElementType(field.FieldType);
                    if (elementType == null || typeof(UnityEngine.Object).IsAssignableFrom(elementType))
                        continue;

                    var elementEventFields = Array.FindAll(elementType.GetFields(EventFieldFlags),
                        f => typeof(UnityEventBase).IsAssignableFrom(f.FieldType));

                    if (elementEventFields.Length > 0)
                        eventFields.Add(new EventField(field, elementEventFields));
                }
            }

            return EventFieldsByType[componentType] = eventFields.ToArray();
        }

        private static Type GetListElementType(Type type)
        {
            if (type.IsArray)
                return type.GetElementType();

            return type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>)
                ? type.GetGenericArguments()[0]
                : null;
        }

        private readonly struct EventField
        {
            public readonly FieldInfo Field;
            public readonly FieldInfo[] ElementEventFields;

            public EventField(FieldInfo field, FieldInfo[] elementEventFields)
            {
                Field = field;
                ElementEventFields = elementEventFields;
            }

            public IEnumerable<UnityEventBase> GetEvents(object component)
            {
                var value = Field.GetValue(component);

                if (ElementEventFields == null)
                {
                    if (value is UnityEventBase unityEvent)
                        yield return unityEvent;
                    yield break;
                }

                if (value is not IList elements)
                    yield break;

                foreach (var element in elements)
                {
                    if (element == null)
                        continue;

                    foreach (var elementEventField in ElementEventFields)
                    {
                        if (elementEventField.GetValue(element) is UnityEventBase unityEvent)
                            yield return unityEvent;
                    }
                }
            }
        }

        /// <summary>
        /// Listeners must match the event's signature (UnityAction, UnityAction&lt;T0&gt;...): a generic subscriber
        /// is built once per event type from its UnityEvent base class.
        /// </summary>
        private static Subscriber GetSubscriber(Type eventType)
        {
            if (SubscribersByEventType.TryGetValue(eventType, out var subscriber))
                return subscriber;

            // Cached even when unsupported or failing, so that each event type is only examined (and reported) once.
            SubscribersByEventType[eventType] = null;

            var baseType = eventType;
            while (baseType != null && !IsUnityEventDefinition(baseType))
                baseType = baseType.BaseType;

            if (baseType == null)
                return null;

            var arguments = baseType.IsGenericType ? baseType.GetGenericArguments() : Type.EmptyTypes;
            var method = typeof(UnityEventRecorderModule).GetMethod("Subscribe" + arguments.Length,
                BindingFlags.NonPublic | BindingFlags.Static);
            if (method == null)
                return null;

            if (arguments.Length > 0)
                method = method.MakeGenericMethod(arguments);

            return SubscribersByEventType[eventType] = (Subscriber)method.CreateDelegate(typeof(Subscriber));
        }

        private static bool IsUnityEventDefinition(Type type)
        {
            if (type == typeof(UnityEngine.Events.UnityEvent))
                return true;
            if (!type.IsGenericType)
                return false;

            var definition = type.GetGenericTypeDefinition();
            return definition == typeof(UnityEvent<>) || definition == typeof(UnityEvent<,>) ||
                   definition == typeof(UnityEvent<,,>) || definition == typeof(UnityEvent<,,,>);
        }

        [Preserve] // Only called by reflection.
        private static Action Subscribe0(UnityEventBase unityEvent, Action onInvoked)
        {
            var e = (UnityEvent)unityEvent;
            UnityAction listener = () => onInvoked();
            e.AddListener(listener);
            return () => e.RemoveListener(listener);
        }

        [Preserve] // Only called by reflection.
        private static Action Subscribe1<T0>(UnityEventBase unityEvent, Action onInvoked)
        {
            var e = (UnityEvent<T0>)unityEvent;
            UnityAction<T0> listener = _ => onInvoked();
            e.AddListener(listener);
            return () => e.RemoveListener(listener);
        }

        [Preserve] // Only called by reflection.
        private static Action Subscribe2<T0, T1>(UnityEventBase unityEvent, Action onInvoked)
        {
            var e = (UnityEvent<T0, T1>)unityEvent;
            UnityAction<T0, T1> listener = (_, _) => onInvoked();
            e.AddListener(listener);
            return () => e.RemoveListener(listener);
        }

        [Preserve] // Only called by reflection.
        private static Action Subscribe3<T0, T1, T2>(UnityEventBase unityEvent, Action onInvoked)
        {
            var e = (UnityEvent<T0, T1, T2>)unityEvent;
            UnityAction<T0, T1, T2> listener = (_, _, _) => onInvoked();
            e.AddListener(listener);
            return () => e.RemoveListener(listener);
        }

        [Preserve] // Only called by reflection.
        private static Action Subscribe4<T0, T1, T2, T3>(UnityEventBase unityEvent, Action onInvoked)
        {
            var e = (UnityEvent<T0, T1, T2, T3>)unityEvent;
            UnityAction<T0, T1, T2, T3> listener = (_, _, _, _) => onInvoked();
            e.AddListener(listener);
            return () => e.RemoveListener(listener);
        }

        /// <summary>
        /// This module records through the hooks' notifications: it has no frame data of its own.
        /// </summary>
        public sealed class NoFrameData : IFrameData
        {
            public void Serialize(FrameDataWriter frameDataWriter)
            {
            }

            public void Dispose()
            {
            }
        }
    }
}
