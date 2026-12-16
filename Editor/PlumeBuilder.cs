using System;
using System.Collections.Generic;
using System.Linq;
using PLUME.Core.Settings;
using PLUME.Editor.Core.Settings;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityRuntimeGuid;
using UnityRuntimeGuid.Editor;
using Logger = PLUME.Core.Logger;
using Object = UnityEngine.Object;

namespace PLUME.Editor
{
    /// <summary>
    /// Builds what a replay loads from one <see cref="ReplayManifest"/>: the GUID registries, which the recorder reads,
    /// and the asset bundle, which the viewer loads. Every player build, from the Build window or a script, builds them
    /// first (<see cref="PlumeBuildPlayerProcessor"/>), and so does PLUME > Build Asset Bundle.
    /// </summary>
    [InitializeOnLoad]
    public static class PlumeBuilder
    {
        static PlumeBuilder()
        {
            // Only the scenes' registries are updated, in place, for the recorder to identify their objects. The
            // manifest's assets cannot be computed: that reopens the scenes from their files, which would ask to save
            // them at every play. The assets registry keeps the manifest of the last bundle built, and the editor
            // registers any other asset when recorded.
            EditorApplication.playModeStateChanged += state =>
            {
                if (state != PlayModeStateChange.ExitingEditMode) return;

                var scenePaths =
                    ReplayManifest.SelectScenePaths(EditorBuildSettingsScene.GetActiveSceneList(EditorBuildSettings.scenes));
                // Even untitled, which is updated without being saved.
                var activeScenePath = SceneManager.GetActiveScene().path;
                if (!scenePaths.Contains(activeScenePath))
                    scenePaths.Add(activeScenePath);
                GuidRegistryUpdater.UpdateScenesGuidRegistry(scenePaths);
            };
        }

        /// <summary>
        /// Builds the GUID registries and the asset bundle of the given scenes (see
        /// <see cref="ReplayManifest.SelectScenePaths"/>). This opens each scene: unsaved changes are saved first, with
        /// the user's consent, and the editor's scenes are restored afterwards.
        /// </summary>
        /// <returns>Whether the bundle was built, agreeing with the registries.</returns>
        public static bool BuildReplay(IEnumerable<string> scenePaths)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                Logger.LogWarning("Asset bundle not built: the modified scenes were not saved.");
                return false;
            }

            var sceneSetup = EditorSceneManager.GetSceneManagerSetup();
            try
            {
                var settings = SettingsEditor.GetSettings<RecorderSettings>();
                var renderPipelines = ReplayManifest
                    .GetRenderPipelines(settings.RenderPipelineExport, settings.CustomRenderPipelineAssets).ToList();
                var renderPipelineNames = renderPipelines.Count > 0
                    ? string.Join(", ", renderPipelines.Select(renderPipeline => renderPipeline.name))
                    : "(none)";
                Logger.Log($"Building asset bundle. Render pipeline export mode: {settings.RenderPipelineExport}. " +
                           $"Exporting render pipeline assets: {renderPipelineNames}.");

                Build(scenePaths, renderPipelines, AssetBundleBuilder.Build);
                AssetBundleBuilder.Zip();
                return true;
            }
            catch (Exception e)
            {
                Logger.LogError("Failed to build asset bundle.");
                Logger.LogException(e);
                return false;
            }
            finally
            {
                // Untitled scenes cannot be reopened.
                if (sceneSetup.Length > 0 && sceneSetup.All(scene => !string.IsNullOrEmpty(scene.path)))
                    EditorSceneManager.RestoreSceneManagerSetup(sceneSetup);
                else
                    EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects);
            }
        }

        /// <summary>
        /// Updates the scenes' registries, computes the manifest, fills the assets registry from it, exports the
        /// particle systems of its scenes (named by their registered GUIDs), builds the bundle and checks that the
        /// bundle holds exactly the assets registered as bundled. The scenes must be saved, and are not restored.
        /// </summary>
        /// <param name="buildBundle">
        /// Builds the bundle of the manifest and of extra assets, returning the paths of the assets it holds.
        /// </param>
        /// <exception cref="InvalidOperationException">The bundle and the assets registry disagree.</exception>
        internal static void Build(IEnumerable<string> scenePaths, IEnumerable<RenderPipelineAsset> renderPipelines,
            Func<ReplayManifest, IReadOnlyCollection<string>, ICollection<string>> buildBundle)
        {
            var selectedScenePaths = ReplayManifest.SelectScenePaths(scenePaths);
            // First: computing the scenes' dependencies opens them for a player build, and the update saves the scenes
            // it updates, which must be saved as the editor has them.
            GuidRegistryUpdater.UpdateScenesGuidRegistry(selectedScenePaths);

            var manifest = ReplayManifest.Compute(selectedScenePaths, renderPipelines);
            UpdateAssetsRegistry(manifest);

#if PARTICLE_SYSTEM_ENABLED
            var bundleOnlyAssetPaths = ParticleSystemSettingsExporter.Export(manifest.ScenePaths);
#else
            var bundleOnlyAssetPaths = new List<string>();
#endif

            var bundledAssetPaths = buildBundle(manifest, bundleOnlyAssetPaths);

            // A built-in asset has a bundle path too, but the viewer has its own.
            var registeredAsBundled = AssetsGuidRegistry.GetOrCreate().GetAllEntries()
                .Where(entry => !string.IsNullOrEmpty(entry.assetBundlePath))
                .Select(entry => AssetDatabase.GetAssetPath(entry.@object))
                .Where(path => !ReplayManifest.IsBuiltin(path));
            var disagreements = FindDisagreements(registeredAsBundled, bundledAssetPaths, bundleOnlyAssetPaths);
            if (disagreements.Count > 0)
                throw new InvalidOperationException(
                    "The asset bundle and the assets GUID registry disagree, so records would not replay:\n" +
                    string.Join("\n", disagreements));
        }

        /// <summary>
        /// Fills the assets registry with the manifest's assets. An asset keeps its GUID (random for a built-in asset),
        /// and the rest of its entry is read again, as it may have been renamed or moved.
        /// </summary>
        internal static void UpdateAssetsRegistry(ReplayManifest manifest)
        {
            var registry = AssetsGuidRegistry.GetOrCreate();
            var previousEntries = registry.Copy().GetAllEntries();
            var assets = new HashSet<Object>(manifest.Assets);
            registry.Clear();

            // In their previous order first, so that the registry asset only changes with its assets.
            foreach (var previousEntry in previousEntries.Where(entry => assets.Contains(entry.@object)))
            {
                var entry = AssetsGuidRegistry.CreateEntry(previousEntry.@object);
                entry.guid = previousEntry.guid;
                registry.TryAdd(entry);
            }

            foreach (var asset in manifest.Assets)
                registry.GetOrCreateEntry(asset);

            registry.Commit();
            AssetDatabase.SaveAssets();
        }

        /// <summary>
        /// The assets registered as bundled that the bundle lacks, which records would declare without the replay
        /// being able to load them, and the bundled assets that nothing registers (but the bundle-only ones), which
        /// records would declare as not bundled.
        /// </summary>
        internal static List<string> FindDisagreements(IEnumerable<string> registeredAsBundledPaths,
            ICollection<string> bundledAssetPaths, ICollection<string> bundleOnlyAssetPaths)
        {
            var registeredPaths = new HashSet<string>(registeredAsBundledPaths);
            return registeredPaths.Where(path => !bundledAssetPaths.Contains(path))
                .Select(path => $"Registered as bundled, not in the bundle: {path}")
                .Concat(bundledAssetPaths
                    .Where(path => !registeredPaths.Contains(path) && !bundleOnlyAssetPaths.Contains(path))
                    .Select(path => $"In the bundle, not registered: {path}"))
                .ToList();
        }
    }

    /// <summary>
    /// Builds the GUID registries and the asset bundle of every player build, from the Build window or a script (e.g.
    /// continuous integration), before the build starts, when bundles can still be built: the player's recorder reads
    /// the registries, and a player without its bundle cannot be replayed.
    /// </summary>
    internal class PlumeBuildPlayerProcessor : BuildPlayerProcessor
    {
        public override void PrepareForBuild(BuildPlayerContext buildPlayerContext)
        {
            if (!PlumeBuilder.BuildReplay(buildPlayerContext.BuildPlayerOptions.scenes ?? Array.Empty<string>()))
                throw new BuildFailedException(
                    "PLUME's asset bundle failed to build, see the console. The player is not built.");
        }
    }

    /// <summary>Prepares every player build, from the Build window or a script (e.g. continuous integration).</summary>
    internal class PlumeBuildPreprocessor : IPreprocessBuildWithReport
    {
        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            foreach (var settings in Resources.LoadAll<Settings>(FileSettingsProvider.BasePath))
            {
                settings.OnValidate();
            }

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
