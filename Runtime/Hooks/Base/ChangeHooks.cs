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
                         "UnityEngine.CharacterController", "UnityEngine.Rigidbody", "UnityEngine.Renderer",
                         "UnityEngine.SpriteRenderer", "UnityEngine.TrailRenderer", "UnityEngine.LineRenderer",
                         "UnityEngine.Terrain",
                         "UnityEngine.ReflectionProbe",
                         "UnityEngine.Rendering.LensFlareComponentSRP",
                         "UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData",
                         "UnityEngine.Rendering.HighDefinition.DecalProjector",
                         "UnityEngine.Rendering.HighDefinition.LocalVolumetricFog",
                         "UnityEngine.Rendering.HighDefinition.StaticLightingSky"
                     })
                hooksRegistry.RegisterChangeNotifications(type, notify);

            hooksRegistry.RegisterChangeNotifications("UnityEngine.Camera", notify, "CopyFrom", "ResetAspect",
                "ResetTransparencySortSettings");
            hooksRegistry.RegisterChangeNotifications("UnityEngine.Light", notify, "Reset");
            // AudioSource.SetCustomCurve is hooked by AudioSourceHooks.
            hooksRegistry.RegisterChangeNotifications("UnityEngine.AudioSource", notify);
            // Instantiates the volume's own profile.
            hooksRegistry.RegisterChangeNotifications("UnityEngine.Rendering.Volume", notify, "get_profile");
            hooksRegistry.RegisterChangeNotifications("UnityEngine.LODGroup", notify, "RecalculateBounds");
            hooksRegistry.RegisterChangeNotifications("UnityEngine.Rendering.HighDefinition.HDAdditionalLightData",
                notify, "SetLightDimmer", "SetShadowDimmer");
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
