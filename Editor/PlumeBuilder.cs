using PLUME.Core.Settings;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityRuntimeGuid.Editor;
using Logger = PLUME.Core.Logger;

namespace PLUME.Editor
{
    [InitializeOnLoad]
    public class PlumeBuilder
    {
        static PlumeBuilder()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state != PlayModeStateChange.ExitingEditMode) return;

                var activeScene = SceneManager.GetActiveScene();
                EditorSceneManager.MarkSceneDirty(activeScene);
                EditorSceneManager.SaveScene(activeScene);

                // Update the registries when entering play mode in the Editor
                GuidRegistryUpdater.UpdateAssetsGuidRegistry(GuidRegistryUpdater.GetAllScenePaths(true));
                GuidRegistryUpdater.UpdateScenesGuidRegistry(GuidRegistryUpdater.GetAllScenePaths(true));
            };

            BuildPlayerWindow.RegisterBuildPlayerHandler(buildPlayerOptions =>
            {
                foreach (var settings in Resources.LoadAll<Settings>(FileSettingsProvider.BasePath))
                {
                    settings.OnValidate();
                }

                // Update the registries when building the application
                GuidRegistryUpdater.UpdateAssetsGuidRegistry(GuidRegistryUpdater.GetAllScenePaths(false));
                GuidRegistryUpdater.UpdateScenesGuidRegistry(GuidRegistryUpdater.GetAllScenePaths(false));

                if (buildPlayerOptions.target == BuildTarget.Android)
                {
                    // Set the minimum SDK version to 24 (Android 7.0) for LSL support
                    if (PlayerSettings.Android.minSdkVersion < AndroidSdkVersions.AndroidApiLevel24)
                    {
                        PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel24;
                        Logger.LogWarning("Minimum SDK version set to 24 (Android 7.0) for LSL support.");
                    }
                }

                AssetBundleBuilder.BuildAssetBundle();
                BuildPlayerWindow.DefaultBuildMethods.BuildPlayer(buildPlayerOptions);
            });
        }
    }
}