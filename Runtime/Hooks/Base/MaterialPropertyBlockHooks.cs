using System;
using PLUME.Core.Hooks;
using UnityEngine;
using UnityEngine.Scripting;

namespace PLUME.Base.Hooks
{
    /// <summary>
    /// Property block changes, so that the properties a block holds are known without probing every shader property.
    /// </summary>
    [Preserve]
    public class MaterialPropertyBlockHooks : IRegisterHooksCallback
    {
        public delegate void OnPropertySetDelegate(MaterialPropertyBlock block, int nameId);

        public delegate void OnClearedDelegate(MaterialPropertyBlock block);

        public static event OnPropertySetDelegate OnPropertySet = delegate { };
        public static event OnClearedDelegate OnCleared = delegate { };

        public void RegisterHooks(HooksRegistry hooksRegistry)
        {
            RegisterSetter<Color>(hooksRegistry, nameof(MaterialPropertyBlock.SetColor));
            RegisterSetter<float>(hooksRegistry, nameof(MaterialPropertyBlock.SetFloat));
            RegisterSetter<int>(hooksRegistry, nameof(MaterialPropertyBlock.SetInt));
            RegisterSetter<int>(hooksRegistry, nameof(MaterialPropertyBlock.SetInteger));
            RegisterSetter<Vector4>(hooksRegistry, nameof(MaterialPropertyBlock.SetVector));
            RegisterSetter<Texture>(hooksRegistry, nameof(MaterialPropertyBlock.SetTexture));

            hooksRegistry.RegisterHook(typeof(MaterialPropertyBlockHooks).GetMethod(nameof(ClearAndNotify)),
                typeof(MaterialPropertyBlock).GetMethod(nameof(MaterialPropertyBlock.Clear), Type.EmptyTypes));
        }

        // Registers the hooks of both overloads of a setter, by property name and by property id.
        private static void RegisterSetter<T>(HooksRegistry hooksRegistry, string setterName)
        {
            foreach (var nameType in new[] { typeof(string), typeof(int) })
            {
                hooksRegistry.RegisterHook(
                    typeof(MaterialPropertyBlockHooks).GetMethod(setterName + "AndNotify",
                        new[] { typeof(MaterialPropertyBlock), nameType, typeof(T) }),
                    typeof(MaterialPropertyBlock).GetMethod(setterName, new[] { nameType, typeof(T) }));
            }
        }

        private static void NotifyPropertySet(MaterialPropertyBlock block, int nameId)
        {
            try
            {
                OnPropertySet(block, nameId);
            }
            catch (Exception e)
            {
                HookErrors.Report($"{nameof(MaterialPropertyBlockHooks)}.{nameof(OnPropertySet)}",
                    "Failed to record a property block change. The application is not affected.", e);
            }
        }

        public static void ClearAndNotify(MaterialPropertyBlock block)
        {
            block.Clear();

            try
            {
                OnCleared(block);
            }
            catch (Exception e)
            {
                HookErrors.Report($"{nameof(MaterialPropertyBlockHooks)}.{nameof(OnCleared)}",
                    "Failed to record a property block change. The application is not affected.", e);
            }
        }

        public static void SetColorAndNotify(MaterialPropertyBlock block, string name, Color value)
        {
            block.SetColor(name, value);
            NotifyPropertySet(block, Shader.PropertyToID(name));
        }

        public static void SetColorAndNotify(MaterialPropertyBlock block, int nameId, Color value)
        {
            block.SetColor(nameId, value);
            NotifyPropertySet(block, nameId);
        }

        public static void SetFloatAndNotify(MaterialPropertyBlock block, string name, float value)
        {
            block.SetFloat(name, value);
            NotifyPropertySet(block, Shader.PropertyToID(name));
        }

        public static void SetFloatAndNotify(MaterialPropertyBlock block, int nameId, float value)
        {
            block.SetFloat(nameId, value);
            NotifyPropertySet(block, nameId);
        }

        public static void SetIntAndNotify(MaterialPropertyBlock block, string name, int value)
        {
            block.SetInt(name, value);
            NotifyPropertySet(block, Shader.PropertyToID(name));
        }

        public static void SetIntAndNotify(MaterialPropertyBlock block, int nameId, int value)
        {
            block.SetInt(nameId, value);
            NotifyPropertySet(block, nameId);
        }

        public static void SetIntegerAndNotify(MaterialPropertyBlock block, string name, int value)
        {
            block.SetInteger(name, value);
            NotifyPropertySet(block, Shader.PropertyToID(name));
        }

        public static void SetIntegerAndNotify(MaterialPropertyBlock block, int nameId, int value)
        {
            block.SetInteger(nameId, value);
            NotifyPropertySet(block, nameId);
        }

        public static void SetVectorAndNotify(MaterialPropertyBlock block, string name, Vector4 value)
        {
            block.SetVector(name, value);
            NotifyPropertySet(block, Shader.PropertyToID(name));
        }

        public static void SetVectorAndNotify(MaterialPropertyBlock block, int nameId, Vector4 value)
        {
            block.SetVector(nameId, value);
            NotifyPropertySet(block, nameId);
        }

        public static void SetTextureAndNotify(MaterialPropertyBlock block, string name, Texture value)
        {
            block.SetTexture(name, value);
            NotifyPropertySet(block, Shader.PropertyToID(name));
        }

        public static void SetTextureAndNotify(MaterialPropertyBlock block, int nameId, Texture value)
        {
            block.SetTexture(nameId, value);
            NotifyPropertySet(block, nameId);
        }
    }
}
