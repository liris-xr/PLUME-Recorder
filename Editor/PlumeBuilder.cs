using System.Linq;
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

                // Updating the scenes' registries opens them, discarding the active scene's unsaved changes. An
                // untitled scene would ask where to save it at every play.
                var activeScene = SceneManager.GetActiveScene();
                if (activeScene.isDirty && !string.IsNullOrEmpty(activeScene.path))
                    EditorSceneManager.SaveScene(activeScene);

                // Update the registries when entering play mode in the Editor
                var scenePaths = GuidRegistryUpdater.GetAllScenePaths(true).ToList();
                GuidRegistryUpdater.UpdateAssetsGuidRegistry(scenePaths);
                GuidRegistryUpdater.UpdateScenesGuidRegistry(scenePaths);
            };

            // The bundle cannot be built during the player's build. A player without its bundle cannot be replayed.
            BuildPlayerWindow.RegisterBuildPlayerHandler(buildPlayerOptions =>
            {
                if (!AssetBundleBuilder.BuildAssetBundle())
                    throw new BuildPlayerWindow.BuildMethodException(
                        "PLUME's asset bundle failed to build, see the console. The player is not built.");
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

            var scenePaths = GuidRegistryUpdater.GetAllScenePaths(false).ToList();
            GuidRegistryUpdater.UpdateAssetsGuidRegistry(scenePaths);
            GuidRegistryUpdater.UpdateScenesGuidRegistry(scenePaths);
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