#if VFX_ENABLED
using System;
using System.Collections.Concurrent;
using PLUME.Core.Hooks;
using UnityEngine;
using UnityEngine.Scripting;
using UnityEngine.VFX;

namespace PLUME.Base.Hooks
{
    /// <summary>
    /// Visual effect property changes and events. Changes only name the property: its value is read when the frame is
    /// recorded, so several changes in a frame are recorded once.
    /// </summary>
    [Preserve]
    public class VisualEffectHooks : IRegisterHooksCallback
    {
        public delegate void OnPropertySetDelegate(VisualEffect effect, int nameId);

        public delegate void OnEventDelegate(VisualEffect effect, string eventName);

        public delegate void OnReinitDelegate(VisualEffect effect);

        public static event OnPropertySetDelegate OnPropertySet = delegate { };
        public static event OnEventDelegate OnEvent = delegate { };
        public static event OnReinitDelegate OnReinit = delegate { };

        // Names of the ids given by Shader.PropertyToID, as events sent by id are recorded by name.
        private static readonly ConcurrentDictionary<int, string> Names = new();

        public void RegisterHooks(HooksRegistry hooksRegistry)
        {
            RegisterSetter<bool>(hooksRegistry, nameof(VisualEffect.SetBool));
            RegisterSetter<int>(hooksRegistry, nameof(VisualEffect.SetInt));
            RegisterSetter<uint>(hooksRegistry, nameof(VisualEffect.SetUInt));
            RegisterSetter<float>(hooksRegistry, nameof(VisualEffect.SetFloat));
            RegisterSetter<Vector2>(hooksRegistry, nameof(VisualEffect.SetVector2));
            RegisterSetter<Vector3>(hooksRegistry, nameof(VisualEffect.SetVector3));
            RegisterSetter<Vector4>(hooksRegistry, nameof(VisualEffect.SetVector4));
            RegisterSetter<Matrix4x4>(hooksRegistry, nameof(VisualEffect.SetMatrix4x4));
            RegisterSetter<Texture>(hooksRegistry, nameof(VisualEffect.SetTexture));
            RegisterSetter<Mesh>(hooksRegistry, nameof(VisualEffect.SetMesh));
            RegisterSetter<AnimationCurve>(hooksRegistry, nameof(VisualEffect.SetAnimationCurve));
            RegisterSetter<Gradient>(hooksRegistry, nameof(VisualEffect.SetGradient));

            foreach (var parameters in new[]
                     {
                         new[] { typeof(string) }, new[] { typeof(int) },
                         new[] { typeof(string), typeof(VFXEventAttribute) },
                         new[] { typeof(int), typeof(VFXEventAttribute) }
                     })
                Register(hooksRegistry, nameof(SendEventAndNotify), nameof(VisualEffect.SendEvent), parameters);

            Register(hooksRegistry, nameof(PlayAndNotify), nameof(VisualEffect.Play));
            Register(hooksRegistry, nameof(PlayAndNotify), nameof(VisualEffect.Play), typeof(VFXEventAttribute));
            Register(hooksRegistry, nameof(StopAndNotify), nameof(VisualEffect.Stop));
            Register(hooksRegistry, nameof(StopAndNotify), nameof(VisualEffect.Stop), typeof(VFXEventAttribute));
            Register(hooksRegistry, nameof(ReinitAndNotify), nameof(VisualEffect.Reinit));

            hooksRegistry.RegisterHook(typeof(VisualEffectHooks).GetMethod(nameof(PropertyToIDAndRemember)),
                typeof(Shader).GetMethod(nameof(Shader.PropertyToID), new[] { typeof(string) }));
        }

        // Registers the hooks of both overloads of a setter, by property name and by property id.
        private static void RegisterSetter<T>(HooksRegistry hooksRegistry, string setterName)
        {
            Register(hooksRegistry, setterName + "AndNotify", setterName, typeof(string), typeof(T));
            Register(hooksRegistry, setterName + "AndNotify", setterName, typeof(int), typeof(T));
        }

        private static void Register(HooksRegistry hooksRegistry, string hookName, string targetName,
            params Type[] parameters)
        {
            var hookParameters = new Type[parameters.Length + 1];
            hookParameters[0] = typeof(VisualEffect);
            parameters.CopyTo(hookParameters, 1);

            hooksRegistry.RegisterHook(typeof(VisualEffectHooks).GetMethod(hookName, hookParameters),
                typeof(VisualEffect).GetMethod(targetName, parameters));
        }

        private static void NotifyPropertySet(VisualEffect effect, int nameId)
        {
            try
            {
                OnPropertySet(effect, nameId);
            }
            catch (Exception e)
            {
                HookErrors.Report($"{nameof(VisualEffectHooks)}.{nameof(OnPropertySet)}",
                    "Failed to record a visual effect property change. The application is not affected.", e);
            }
        }

        private static void NotifyEvent(VisualEffect effect, int eventNameId)
        {
            if (eventNameId == VisualEffectAsset.PlayEventID)
                NotifyEvent(effect, VisualEffectAsset.PlayEventName);
            else if (eventNameId == VisualEffectAsset.StopEventID)
                NotifyEvent(effect, VisualEffectAsset.StopEventName);
            else if (Names.TryGetValue(eventNameId, out var eventName))
                NotifyEvent(effect, eventName);
        }

        internal static void NotifyEvent(VisualEffect effect, string eventName)
        {
            try
            {
                OnEvent(effect, eventName);
            }
            catch (Exception e)
            {
                HookErrors.Report($"{nameof(VisualEffectHooks)}.{nameof(OnEvent)}",
                    "Failed to record a visual effect event. The application is not affected.", e);
            }
        }

        public static void SetBoolAndNotify(VisualEffect effect, string name, bool value)
        {
            effect.SetBool(name, value);
            NotifyPropertySet(effect, Shader.PropertyToID(name));
        }

        public static void SetBoolAndNotify(VisualEffect effect, int nameId, bool value)
        {
            effect.SetBool(nameId, value);
            NotifyPropertySet(effect, nameId);
        }

        public static void SetIntAndNotify(VisualEffect effect, string name, int value)
        {
            effect.SetInt(name, value);
            NotifyPropertySet(effect, Shader.PropertyToID(name));
        }

        public static void SetIntAndNotify(VisualEffect effect, int nameId, int value)
        {
            effect.SetInt(nameId, value);
            NotifyPropertySet(effect, nameId);
        }

        public static void SetUIntAndNotify(VisualEffect effect, string name, uint value)
        {
            effect.SetUInt(name, value);
            NotifyPropertySet(effect, Shader.PropertyToID(name));
        }

        public static void SetUIntAndNotify(VisualEffect effect, int nameId, uint value)
        {
            effect.SetUInt(nameId, value);
            NotifyPropertySet(effect, nameId);
        }

        public static void SetFloatAndNotify(VisualEffect effect, string name, float value)
        {
            effect.SetFloat(name, value);
            NotifyPropertySet(effect, Shader.PropertyToID(name));
        }

        public static void SetFloatAndNotify(VisualEffect effect, int nameId, float value)
        {
            effect.SetFloat(nameId, value);
            NotifyPropertySet(effect, nameId);
        }

        public static void SetVector2AndNotify(VisualEffect effect, string name, Vector2 value)
        {
            effect.SetVector2(name, value);
            NotifyPropertySet(effect, Shader.PropertyToID(name));
        }

        public static void SetVector2AndNotify(VisualEffect effect, int nameId, Vector2 value)
        {
            effect.SetVector2(nameId, value);
            NotifyPropertySet(effect, nameId);
        }

        public static void SetVector3AndNotify(VisualEffect effect, string name, Vector3 value)
        {
            effect.SetVector3(name, value);
            NotifyPropertySet(effect, Shader.PropertyToID(name));
        }

        public static void SetVector3AndNotify(VisualEffect effect, int nameId, Vector3 value)
        {
            effect.SetVector3(nameId, value);
            NotifyPropertySet(effect, nameId);
        }

        public static void SetVector4AndNotify(VisualEffect effect, string name, Vector4 value)
        {
            effect.SetVector4(name, value);
            NotifyPropertySet(effect, Shader.PropertyToID(name));
        }

        public static void SetVector4AndNotify(VisualEffect effect, int nameId, Vector4 value)
        {
            effect.SetVector4(nameId, value);
            NotifyPropertySet(effect, nameId);
        }

        public static void SetMatrix4x4AndNotify(VisualEffect effect, string name, Matrix4x4 value)
        {
            effect.SetMatrix4x4(name, value);
            NotifyPropertySet(effect, Shader.PropertyToID(name));
        }

        public static void SetMatrix4x4AndNotify(VisualEffect effect, int nameId, Matrix4x4 value)
        {
            effect.SetMatrix4x4(nameId, value);
            NotifyPropertySet(effect, nameId);
        }

        public static void SetTextureAndNotify(VisualEffect effect, string name, Texture value)
        {
            effect.SetTexture(name, value);
            NotifyPropertySet(effect, Shader.PropertyToID(name));
        }

        public static void SetTextureAndNotify(VisualEffect effect, int nameId, Texture value)
        {
            effect.SetTexture(nameId, value);
            NotifyPropertySet(effect, nameId);
        }

        public static void SetMeshAndNotify(VisualEffect effect, string name, Mesh value)
        {
            effect.SetMesh(name, value);
            NotifyPropertySet(effect, Shader.PropertyToID(name));
        }

        public static void SetMeshAndNotify(VisualEffect effect, int nameId, Mesh value)
        {
            effect.SetMesh(nameId, value);
            NotifyPropertySet(effect, nameId);
        }

        public static void SetAnimationCurveAndNotify(VisualEffect effect, string name, AnimationCurve value)
        {
            effect.SetAnimationCurve(name, value);
            NotifyPropertySet(effect, Shader.PropertyToID(name));
        }

        public static void SetAnimationCurveAndNotify(VisualEffect effect, int nameId, AnimationCurve value)
        {
            effect.SetAnimationCurve(nameId, value);
            NotifyPropertySet(effect, nameId);
        }

        public static void SetGradientAndNotify(VisualEffect effect, string name, Gradient value)
        {
            effect.SetGradient(name, value);
            NotifyPropertySet(effect, Shader.PropertyToID(name));
        }

        public static void SetGradientAndNotify(VisualEffect effect, int nameId, Gradient value)
        {
            effect.SetGradient(nameId, value);
            NotifyPropertySet(effect, nameId);
        }

        public static void SendEventAndNotify(VisualEffect effect, string eventName)
        {
            effect.SendEvent(eventName);
            NotifyEvent(effect, eventName);
        }

        public static void SendEventAndNotify(VisualEffect effect, int eventNameId)
        {
            effect.SendEvent(eventNameId);
            NotifyEvent(effect, eventNameId);
        }

        // The event attribute is not recorded: the event is replayed with the effect's default attributes.
        public static void SendEventAndNotify(VisualEffect effect, string eventName, VFXEventAttribute attribute)
        {
            effect.SendEvent(eventName, attribute);
            NotifyEvent(effect, eventName);
        }

        public static void SendEventAndNotify(VisualEffect effect, int eventNameId, VFXEventAttribute attribute)
        {
            effect.SendEvent(eventNameId, attribute);
            NotifyEvent(effect, eventNameId);
        }

        public static void PlayAndNotify(VisualEffect effect)
        {
            effect.Play();
            NotifyEvent(effect, VisualEffectAsset.PlayEventName);
        }

        public static void PlayAndNotify(VisualEffect effect, VFXEventAttribute attribute)
        {
            effect.Play(attribute);
            NotifyEvent(effect, VisualEffectAsset.PlayEventName);
        }

        public static void StopAndNotify(VisualEffect effect)
        {
            effect.Stop();
            NotifyEvent(effect, VisualEffectAsset.StopEventName);
        }

        public static void StopAndNotify(VisualEffect effect, VFXEventAttribute attribute)
        {
            effect.Stop(attribute);
            NotifyEvent(effect, VisualEffectAsset.StopEventName);
        }

        public static void ReinitAndNotify(VisualEffect effect)
        {
            effect.Reinit();
            NotifyReinit(effect);
        }

        internal static void NotifyReinit(VisualEffect effect)
        {
            try
            {
                OnReinit(effect);
            }
            catch (Exception e)
            {
                HookErrors.Report($"{nameof(VisualEffectHooks)}.{nameof(OnReinit)}",
                    "Failed to record a visual effect reinitialization. The application is not affected.", e);
            }
        }

        public static int PropertyToIDAndRemember(string name)
        {
            var id = Shader.PropertyToID(name);
            Names.TryAdd(id, name);
            return id;
        }
    }
}
#endif
