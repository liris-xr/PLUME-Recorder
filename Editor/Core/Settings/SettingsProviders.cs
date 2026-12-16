using System.Linq;
using UnityEditor;

namespace PLUME.Editor.Core.Settings
{
    public static class SettingsProviders
    {
        // One Project Settings page per settings type, at the path the type declares.
        [SettingsProviderGroup]
        public static SettingsProvider[] CreateSettingsProviders()
        {
            var getSettings = typeof(SettingsEditor).GetMethod(nameof(SettingsEditor.GetSettings));
            return TypeCache.GetTypesDerivedFrom<PLUME.Core.Settings.Settings>()
                .Where(type => !type.IsAbstract)
                .Select(type =>
                {
                    var settings = (PLUME.Core.Settings.Settings)getSettings.MakeGenericMethod(type).Invoke(null, null);
                    var provider =
                        AssetSettingsProvider.CreateProviderFromObject(settings.GetSettingsWindowPath(), settings);
                    provider.keywords =
                        SettingsProvider.GetSearchKeywordsFromSerializedObject(new SerializedObject(settings));
                    return provider;
                })
                .ToArray();
        }
    }
}
