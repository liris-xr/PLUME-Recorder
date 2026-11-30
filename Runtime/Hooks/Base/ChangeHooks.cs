using System;
using PLUME.Core.Hooks;
using UnityEngine.Scripting;
using Object = UnityEngine.Object;

namespace PLUME.Base.Hooks
{
    /// <summary>
    /// Changes of components whose state is only recorded when it may have changed, instead of being polled every
    /// frame. Animation writes their state without any notification: animated components are still polled.
    /// </summary>
    [Preserve]
    public class ChangeHooks : IRegisterHooksCallback
    {
        public delegate void OnChangedDelegate(Object obj);

        public static event OnChangedDelegate OnChanged = delegate { };

        public void RegisterHooks(HooksRegistry hooksRegistry)
        {
            var notify = typeof(ChangeHooks).GetMethod(nameof(NotifyChanged));

            // Declaring types of the recorded members, e.g. Behaviour for enabled.
            foreach (var type in new[]
                     {
                         "UnityEngine.Behaviour", "UnityEngine.Collider", "UnityEngine.BoxCollider",
                         "UnityEngine.SphereCollider", "UnityEngine.CapsuleCollider", "UnityEngine.MeshCollider",
                         "UnityEngine.CharacterController", "UnityEngine.LODGroup", "UnityEngine.Renderer",
                         "UnityEngine.SpriteRenderer", "UnityEngine.TrailRenderer", "UnityEngine.Camera",
                         "UnityEngine.Light", "UnityEngine.Terrain",
                         "UnityEngine.ReflectionProbe", "UnityEngine.Rendering.Volume",
                         "UnityEngine.Rendering.LensFlareComponentSRP",
                         "UnityEngine.Rendering.HighDefinition.HDAdditionalLightData",
                         "UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData",
                         "UnityEngine.Rendering.HighDefinition.DecalProjector",
                         "UnityEngine.Rendering.HighDefinition.LocalVolumetricFog",
                         "UnityEngine.Rendering.HighDefinition.StaticLightingSky"
                     })
                hooksRegistry.RegisterChangeNotifications(type, notify);

            hooksRegistry.RegisterChangeNotifications("UnityEngine.Rendering.HighDefinition.HDProbe", notify,
                "get_influenceVolume");
            hooksRegistry.RegisterChangeNotifications(
                "UnityEngine.Rendering.HighDefinition.ReflectionProxyVolumeComponent", notify, "get_proxyVolume");
        }

        public static void NotifyChanged(Object obj)
        {
            try
            {
                OnChanged(obj);
            }
            catch (Exception e)
            {
                HookErrors.Report($"{nameof(ChangeHooks)}.{nameof(OnChanged)}",
                    "Failed to record a component change. The application is not affected.", e);
            }
        }
    }
}
