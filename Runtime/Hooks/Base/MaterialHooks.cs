using System;
using PLUME.Core.Hooks;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Scripting;
using Object = UnityEngine.Object;

namespace PLUME.Base.Hooks
{
    /// <summary>
    /// Material creations and changes. Changes only name the property: its value is read when the frame is recorded,
    /// so several changes in a frame are recorded once.
    /// </summary>
    [Preserve]
    public class MaterialHooks : IRegisterHooksCallback
    {
        public delegate void OnCreatedDelegate(Material material, Object source);

        public delegate void OnPropertyChangedDelegate(Material material, int nameId);

        public delegate void OnKeywordChangedDelegate(Material material, string keyword, bool enabled);

        public delegate void OnShaderOrRenderQueueChangedDelegate(Material material);

        public delegate void OnAllPropertiesChangedDelegate(Material material);

        // The source is the material or shader the material was created from.
        public static event OnCreatedDelegate OnCreated = delegate { };
        public static event OnPropertyChangedDelegate OnPropertyChanged = delegate { };
        public static event OnKeywordChangedDelegate OnKeywordChanged = delegate { };
        public static event OnShaderOrRenderQueueChangedDelegate OnShaderOrRenderQueueChanged = delegate { };

        // Changes of any property or keyword, e.g. Lerp or CopyPropertiesFromMaterial.
        public static event OnAllPropertiesChangedDelegate OnAllPropertiesChanged = delegate { };

        public void RegisterHooks(HooksRegistry hooksRegistry)
        {
            RegisterSetter<Color>(hooksRegistry, nameof(Material.SetColor), nameof(SetColorAndNotify));
            RegisterSetter<float>(hooksRegistry, nameof(Material.SetFloat), nameof(SetFloatAndNotify));
            RegisterSetter<int>(hooksRegistry, nameof(Material.SetInt), nameof(SetIntAndNotify));
            RegisterSetter<int>(hooksRegistry, nameof(Material.SetInteger), nameof(SetIntegerAndNotify));
            RegisterSetter<Vector4>(hooksRegistry, nameof(Material.SetVector), nameof(SetVectorAndNotify));
            RegisterSetter<Texture>(hooksRegistry, nameof(Material.SetTexture), nameof(SetTextureAndNotify));
            RegisterSetter<Vector2>(hooksRegistry, nameof(Material.SetTextureOffset), nameof(SetTextureOffsetAndNotify));
            RegisterSetter<Vector2>(hooksRegistry, nameof(Material.SetTextureScale), nameof(SetTextureScaleAndNotify));

            RegisterPropertySetter(hooksRegistry, nameof(Material.color), nameof(SetColorPropertyAndNotify));
            RegisterPropertySetter(hooksRegistry, nameof(Material.mainTexture), nameof(SetMainTextureAndNotify));
            RegisterPropertySetter(hooksRegistry, nameof(Material.mainTextureOffset),
                nameof(SetMainTextureOffsetAndNotify));
            RegisterPropertySetter(hooksRegistry, nameof(Material.mainTextureScale),
                nameof(SetMainTextureScaleAndNotify));
            RegisterPropertySetter(hooksRegistry, nameof(Material.shader), nameof(SetShaderAndNotify));
            RegisterPropertySetter(hooksRegistry, nameof(Material.renderQueue), nameof(SetRenderQueueAndNotify));

            hooksRegistry.RegisterHook(typeof(MaterialHooks).GetMethod(nameof(EnableKeywordAndNotify)),
                typeof(Material).GetMethod(nameof(Material.EnableKeyword), new[] { typeof(string) }));
            hooksRegistry.RegisterHook(typeof(MaterialHooks).GetMethod(nameof(DisableKeywordAndNotify)),
                typeof(Material).GetMethod(nameof(Material.DisableKeyword), new[] { typeof(string) }));

            hooksRegistry.RegisterHook(typeof(MaterialHooks).GetMethod(nameof(CreateAndNotify), new[] { typeof(Shader) }),
                typeof(Material).GetConstructor(new[] { typeof(Shader) }));
            hooksRegistry.RegisterHook(
                typeof(MaterialHooks).GetMethod(nameof(CreateAndNotify), new[] { typeof(Material) }),
                typeof(Material).GetConstructor(new[] { typeof(Material) }));

            // The methods and setters not hooked above (e.g. shaderKeywords) change unknown properties.
            hooksRegistry.RegisterChangeNotifications("UnityEngine.Material",
                typeof(MaterialHooks).GetMethod(nameof(NotifyAllPropertiesChanged)), nameof(Material.Lerp),
                nameof(Material.CopyPropertiesFromMaterial), nameof(Material.CopyMatchingPropertiesFromMaterial),
                nameof(Material.SetKeyword), nameof(Material.EnableKeyword), nameof(Material.DisableKeyword));
        }

        public static void NotifyAllPropertiesChanged(Object obj)
        {
            try
            {
                OnAllPropertiesChanged((Material)obj);
            }
            catch (Exception e)
            {
                HookErrors.Report($"{nameof(MaterialHooks)}.{nameof(OnAllPropertiesChanged)}",
                    "Failed to record a material change. The application is not affected.", e);
            }
        }

        // Registers the hooks of both overloads of a setter, by property name and by property id.
        private static void RegisterSetter<T>(HooksRegistry hooksRegistry, string setterName, string hookName)
        {
            foreach (var nameType in new[] { typeof(string), typeof(int) })
            {
                hooksRegistry.RegisterHook(
                    typeof(MaterialHooks).GetMethod(hookName, new[] { typeof(Material), nameType, typeof(T) }),
                    typeof(Material).GetMethod(setterName, new[] { nameType, typeof(T) }));
            }
        }

        private static void RegisterPropertySetter(HooksRegistry hooksRegistry, string propertyName, string hookName)
        {
            hooksRegistry.RegisterHook(typeof(MaterialHooks).GetMethod(hookName),
                typeof(Material).GetProperty(propertyName)!.GetSetMethod());
        }

        internal static void NotifyCreated(Material material, Object source)
        {
            try
            {
                OnCreated(material, source);
            }
            catch (Exception e)
            {
                HookErrors.Report($"{nameof(MaterialHooks)}.{nameof(OnCreated)}",
                    "Failed to record a material creation. The application is not affected.", e);
            }
        }

        internal static void NotifyPropertyChanged(Material material, int nameId)
        {
            try
            {
                OnPropertyChanged(material, nameId);
            }
            catch (Exception e)
            {
                HookErrors.Report($"{nameof(MaterialHooks)}.{nameof(OnPropertyChanged)}",
                    "Failed to record a material property change. The application is not affected.", e);
            }
        }

        internal static void NotifyKeywordChanged(Material material, string keyword, bool enabled)
        {
            try
            {
                OnKeywordChanged(material, keyword, enabled);
            }
            catch (Exception e)
            {
                HookErrors.Report($"{nameof(MaterialHooks)}.{nameof(OnKeywordChanged)}",
                    "Failed to record a material keyword change. The application is not affected.", e);
            }
        }

        internal static void NotifyShaderOrRenderQueueChanged(Material material)
        {
            try
            {
                OnShaderOrRenderQueueChanged(material);
            }
            catch (Exception e)
            {
                HookErrors.Report($"{nameof(MaterialHooks)}.{nameof(OnShaderOrRenderQueueChanged)}",
                    "Failed to record a material shader change. The application is not affected.", e);
            }
        }

        // The main color and texture are the properties flagged as such in the shader, or _Color and _MainTex.
        internal static int GetMainPropertyId(Material material, ShaderPropertyFlags flag, string defaultName)
        {
            var shader = material.shader;

            for (var i = 0; i < shader.GetPropertyCount(); i++)
            {
                if ((shader.GetPropertyFlags(i) & flag) != 0)
                    return shader.GetPropertyNameId(i);
            }

            return Shader.PropertyToID(defaultName);
        }

        public static Material CreateAndNotify(Shader shader)
        {
            var material = new Material(shader);
            NotifyCreated(material, shader);
            return material;
        }

        public static Material CreateAndNotify(Material source)
        {
            var material = new Material(source);
            NotifyCreated(material, source);
            return material;
        }

        public static void SetColorAndNotify(Material material, string name, Color value)
        {
            material.SetColor(name, value);
            NotifyPropertyChanged(material, Shader.PropertyToID(name));
        }

        public static void SetColorAndNotify(Material material, int nameId, Color value)
        {
            material.SetColor(nameId, value);
            NotifyPropertyChanged(material, nameId);
        }

        public static void SetFloatAndNotify(Material material, string name, float value)
        {
            material.SetFloat(name, value);
            NotifyPropertyChanged(material, Shader.PropertyToID(name));
        }

        public static void SetFloatAndNotify(Material material, int nameId, float value)
        {
            material.SetFloat(nameId, value);
            NotifyPropertyChanged(material, nameId);
        }

        public static void SetIntAndNotify(Material material, string name, int value)
        {
            material.SetInt(name, value);
            NotifyPropertyChanged(material, Shader.PropertyToID(name));
        }

        public static void SetIntAndNotify(Material material, int nameId, int value)
        {
            material.SetInt(nameId, value);
            NotifyPropertyChanged(material, nameId);
        }

        public static void SetIntegerAndNotify(Material material, string name, int value)
        {
            material.SetInteger(name, value);
            NotifyPropertyChanged(material, Shader.PropertyToID(name));
        }

        public static void SetIntegerAndNotify(Material material, int nameId, int value)
        {
            material.SetInteger(nameId, value);
            NotifyPropertyChanged(material, nameId);
        }

        public static void SetVectorAndNotify(Material material, string name, Vector4 value)
        {
            material.SetVector(name, value);
            NotifyPropertyChanged(material, Shader.PropertyToID(name));
        }

        public static void SetVectorAndNotify(Material material, int nameId, Vector4 value)
        {
            material.SetVector(nameId, value);
            NotifyPropertyChanged(material, nameId);
        }

        public static void SetTextureAndNotify(Material material, string name, Texture value)
        {
            material.SetTexture(name, value);
            NotifyPropertyChanged(material, Shader.PropertyToID(name));
        }

        public static void SetTextureAndNotify(Material material, int nameId, Texture value)
        {
            material.SetTexture(nameId, value);
            NotifyPropertyChanged(material, nameId);
        }

        public static void SetTextureOffsetAndNotify(Material material, string name, Vector2 value)
        {
            material.SetTextureOffset(name, value);
            NotifyPropertyChanged(material, Shader.PropertyToID(name));
        }

        public static void SetTextureOffsetAndNotify(Material material, int nameId, Vector2 value)
        {
            material.SetTextureOffset(nameId, value);
            NotifyPropertyChanged(material, nameId);
        }

        public static void SetTextureScaleAndNotify(Material material, string name, Vector2 value)
        {
            material.SetTextureScale(name, value);
            NotifyPropertyChanged(material, Shader.PropertyToID(name));
        }

        public static void SetTextureScaleAndNotify(Material material, int nameId, Vector2 value)
        {
            material.SetTextureScale(nameId, value);
            NotifyPropertyChanged(material, nameId);
        }

        public static void SetColorPropertyAndNotify(Material material, Color value)
        {
            material.color = value;
            NotifyPropertyChanged(material, GetMainPropertyId(material, ShaderPropertyFlags.MainColor, "_Color"));
        }

        public static void SetMainTextureAndNotify(Material material, Texture value)
        {
            material.mainTexture = value;
            NotifyPropertyChanged(material, GetMainPropertyId(material, ShaderPropertyFlags.MainTexture, "_MainTex"));
        }

        public static void SetMainTextureOffsetAndNotify(Material material, Vector2 value)
        {
            material.mainTextureOffset = value;
            NotifyPropertyChanged(material, GetMainPropertyId(material, ShaderPropertyFlags.MainTexture, "_MainTex"));
        }

        public static void SetMainTextureScaleAndNotify(Material material, Vector2 value)
        {
            material.mainTextureScale = value;
            NotifyPropertyChanged(material, GetMainPropertyId(material, ShaderPropertyFlags.MainTexture, "_MainTex"));
        }

        public static void SetShaderAndNotify(Material material, Shader value)
        {
            material.shader = value;
            NotifyShaderOrRenderQueueChanged(material);
        }

        public static void SetRenderQueueAndNotify(Material material, int value)
        {
            material.renderQueue = value;
            NotifyShaderOrRenderQueueChanged(material);
        }

        public static void EnableKeywordAndNotify(Material material, string keyword)
        {
            material.EnableKeyword(keyword);
            NotifyKeywordChanged(material, keyword, true);
        }

        public static void DisableKeywordAndNotify(Material material, string keyword)
        {
            material.DisableKeyword(keyword);
            NotifyKeywordChanged(material, keyword, false);
        }
    }
}
