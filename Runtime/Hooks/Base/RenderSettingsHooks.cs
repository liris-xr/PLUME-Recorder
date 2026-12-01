using System;
using PLUME.Core.Hooks;
using UnityEngine.Scripting;

namespace PLUME.Base.Hooks
{
    /// <summary>
    /// Changes of the global render, lightmap and quality settings. Loading a scene also sets the render and lightmap
    /// settings.
    /// </summary>
    [Preserve]
    public class RenderSettingsHooks : IRegisterHooksCallback
    {
        public static event Action OnRenderSettingsChanged = delegate { };
        public static event Action OnLightmapSettingsChanged = delegate { };
        public static event Action OnQualitySettingsChanged = delegate { };

        public void RegisterHooks(HooksRegistry hooksRegistry)
        {
            hooksRegistry.RegisterChangeNotifications("UnityEngine.RenderSettings",
                typeof(RenderSettingsHooks).GetMethod(nameof(NotifyRenderSettingsChanged)));
            hooksRegistry.RegisterChangeNotifications("UnityEngine.LightmapSettings",
                typeof(RenderSettingsHooks).GetMethod(nameof(NotifyLightmapSettingsChanged)));
            hooksRegistry.RegisterChangeNotifications("UnityEngine.QualitySettings",
                typeof(RenderSettingsHooks).GetMethod(nameof(NotifyQualitySettingsChanged)), "SetQualityLevel");
        }

        public static void NotifyRenderSettingsChanged() =>
            Notify(OnRenderSettingsChanged, nameof(OnRenderSettingsChanged));

        public static void NotifyLightmapSettingsChanged() =>
            Notify(OnLightmapSettingsChanged, nameof(OnLightmapSettingsChanged));

        public static void NotifyQualitySettingsChanged() =>
            Notify(OnQualitySettingsChanged, nameof(OnQualitySettingsChanged));

        private static void Notify(Action onChanged, string eventName)
        {
            try
            {
                onChanged();
            }
            catch (Exception e)
            {
                HookErrors.Report($"{nameof(RenderSettingsHooks)}.{eventName}",
                    "Failed to record a settings change. The application is not affected.", e);
            }
        }
    }
}
