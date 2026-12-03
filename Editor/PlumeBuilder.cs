using PLUME.Core.Settings;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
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

            // The bundle cannot be built during the player's build.
            BuildPlayerWindow.RegisterBuildPlayerHandler(buildPlayerOptions =>
            {
                AssetBundleBuilder.BuildAssetBundle();
                BuildPlayerWindow.DefaultBuildMethods.BuildPlayer(buildPlayerOptions);
            });
        }
    }

    /// <summary>
    /// Prepares every player build, from the Build window or a script (e.g. continuous integration): the GUID
    /// registries of the scenes and assets are updated, as the recorder reads them in the player.
    /// </summary>
    internal class PlumeBuildPreprocessor : IPreprocessBuildWithReport
    {
        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            foreach (var settings in Resources.LoadAll<Settings>(FileSettingsProvider.BasePath))
            {
                settings.OnValidate();
            }

            GuidRegistryUpdater.UpdateAssetsGuidRegistry(GuidRegistryUpdater.GetAllScenePaths(false));
            GuidRegistryUpdater.UpdateScenesGuidRegistry(GuidRegistryUpdater.GetAllScenePaths(false));
            AssetDatabase.SaveAssets();

            if (report.summary.platform == BuildTarget.Android)
            {
                // Set the minimum SDK version to 24 (Android 7.0) for LSL support
                if (PlayerSettings.Android.minSdkVersion < AndroidSdkVersions.AndroidApiLevel24)
                {
                    PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel24;
                    Logger.LogWarning("Minimum SDK version set to 24 (Android 7.0) for LSL support.");
                }
            }
        }
    }
}