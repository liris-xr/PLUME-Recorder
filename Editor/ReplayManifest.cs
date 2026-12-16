using System;
using System.Collections.Generic;
using System.Linq;
using PLUME.Core.Settings;
using UnityEditor;
using UnityEditor.Build.Content;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Logger = PLUME.Core.Logger;
using Object = UnityEngine.Object;

namespace PLUME.Editor
{
    /// <summary>
    /// What a replay can load: the scenes and assets of the asset bundle, and Unity's built-in assets, which the viewer
    /// has. The GUID registries are filled from it and the bundle is built from it, so that a record declares an asset
    /// as bundled exactly when the bundle holds it.
    /// </summary>
    public sealed class ReplayManifest
    {
        // Where Unity keeps its built-in assets, which AssetsGuidRegistry tells apart by these paths too.
        private const string BuiltinExtraResourcesPath = "Resources/unity_builtin_extra";
        private const string BuiltinResourcesPath = "Library/unity default resources";

        public IReadOnlyList<string> ScenePaths { get; }

        /// <summary>The assets to register: those of <see cref="BundledAssetPaths"/>, and the built-in ones.</summary>
        public IReadOnlyList<Object> Assets { get; }

        /// <summary>The files of the assets to bundle.</summary>
        public IReadOnlyList<string> BundledAssetPaths { get; }

        public IReadOnlyList<string> DiffusionProfilePaths { get; }

        private ReplayManifest(IReadOnlyList<string> scenePaths, IReadOnlyList<Object> assets,
            IReadOnlyList<string> bundledAssetPaths, IReadOnlyList<string> diffusionProfilePaths)
        {
            ScenePaths = scenePaths;
            Assets = assets;
            BundledAssetPaths = bundledAssetPaths;
            DiffusionProfilePaths = diffusionProfilePaths;
        }

        /// <summary>
        /// Computes the manifest of a build of the given scenes (see <see cref="SelectScenePaths"/>), exporting the given
        /// render pipelines. Computing a scene's dependencies opens it: the open scenes must be saved, and are not
        /// restored.
        /// </summary>
        /// <exception cref="InvalidOperationException">There is no scene to build.</exception>
        public static ReplayManifest Compute(IEnumerable<string> scenePaths,
            IEnumerable<RenderPipelineAsset> renderPipelines)
        {
            var selectedScenePaths = SelectScenePaths(scenePaths);
            if (selectedScenePaths.Count == 0)
                throw new InvalidOperationException(
                    "No scene to build: add scenes to the build settings, or save the active scene.");

            var assets = new List<Object>();
            var addedAssets = new HashSet<Object>();

            void Add(Object asset)
            {
                if (asset == null || addedAssets.Contains(asset))
                    return;
                // Editor types are not registered. Scripts (MonoScript) are not bundled either: the replay binds
                // scripted objects by assembly and class name to its own assemblies. Bundling a script redirects the
                // m_Script of the ScriptableObjects of the bundle to it, which fails to resolve at load time and
                // silently drops the object (observed with VolumeProfile).
                if (asset.GetType().Namespace == typeof(UnityEditor.Editor).Namespace)
                    return;
                var path = AssetDatabase.GetAssetPath(asset);
                if (!IsBundleable(path) && !IsBuiltin(path))
                    return;
                addedAssets.Add(asset);
                assets.Add(asset);
            }

            // For the viewer's platform, as the bundle is built.
            var buildSettings = new BuildSettings
            {
                target = BuildTarget.StandaloneWindows64,
                buildFlags = ContentBuildFlags.None,
                group = BuildTargetGroup.Standalone,
                subtarget = (int)StandaloneBuildSubtarget.Player
            };
            var buildUsageTagSet = new BuildUsageTagSet();
            var usageCache = new BuildUsageCache();

            foreach (var scenePath in selectedScenePaths)
            {
                var sceneDependencyInfo = ContentBuildInterface.CalculatePlayerDependenciesForScene(scenePath,
                    buildSettings, buildUsageTagSet, usageCache, DependencyType.DefaultDependencies);
                foreach (var objectId in sceneDependencyInfo.referencedObjects)
                    Add(ObjectIdentifier.ToObject(objectId));
            }

            foreach (var renderPipeline in renderPipelines)
            {
                Add(renderPipeline);
                // Objects created at runtime (e.g. GameObject.CreatePrimitive) use the pipeline's default materials,
                // which no scene references.
                Add(renderPipeline.defaultMaterial);
                Add(renderPipeline.defaultParticleMaterial);
                Add(renderPipeline.defaultLineMaterial);
                Add(renderPipeline.defaultTerrainMaterial);
                Add(renderPipeline.defaultUIMaterial);
            }

#if HDRP_ENABLED
            // HDRP applies its default volume profile (sky, exposure...) to every scene, which none references.
            Add(PLUME.Base.Module.Unity.HDRP.HDRPGlobalSettingsRecorderModule.GetDefaultVolumeProfile());
#endif

#if URP_ENABLED
            Add(GraphicsSettings.GetSettingsForRenderPipeline<UnityEngine.Rendering.Universal.UniversalRenderPipeline>());
#endif

            // HDRP references diffusion profiles by a baked GUID/hash rather than an object reference, so the scene
            // dependency walk above never includes them. Without the profile assets in the bundle, subsurface
            // materials (e.g. skin) fall back to the neutral profile and render bright red on replay. Add every
            // project diffusion profile explicitly. Queried by type name so no HDRP assembly reference is needed;
            // a no-op for non-HDRP projects (no such assets exist).
            var diffusionProfilePaths = AssetDatabase
                .FindAssets("t:DiffusionProfileSettings", new[] { "Assets" })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(path => !string.IsNullOrEmpty(path))
                .ToList();
            foreach (var diffusionProfilePath in diffusionProfilePaths)
                Add(AssetDatabase.LoadMainAssetAtPath(diffusionProfilePath));

            var bundledAssetPaths = assets.Select(AssetDatabase.GetAssetPath).Where(IsBundleable).Distinct().ToList();
            return new ReplayManifest(selectedScenePaths, assets, bundledAssetPaths, diffusionProfilePaths);
        }

        /// <summary>
        /// The scenes of a build that exist, or else the active scene if saved: computing the dependencies of a scene
        /// that no longer exists crashes the editor, and an untitled scene cannot be bundled.
        /// </summary>
        internal static List<string> SelectScenePaths(IEnumerable<string> scenePaths)
        {
            var requestedScenePaths = scenePaths.Distinct().ToList();
            var missingScenePaths = requestedScenePaths
                .Where(path => string.IsNullOrEmpty(
                    AssetDatabase.AssetPathToGUID(path, AssetPathToGUIDOptions.OnlyExistingAssets)))
                .ToList();
            if (missingScenePaths.Count > 0)
                Logger.LogWarning("Skipping the scenes of the build that do not exist: " +
                                  string.Join(", ", missingScenePaths));

            var selectedScenePaths = requestedScenePaths.Except(missingScenePaths).ToList();
            var activeScenePath = SceneManager.GetActiveScene().path;
            if (selectedScenePaths.Count == 0 && !string.IsNullOrEmpty(activeScenePath))
                selectedScenePaths.Add(activeScenePath);
            return selectedScenePaths;
        }

        /// <summary>
        /// The render pipeline assets to export. Bundling one drags in its whole shader-variant set, the dominant build
        /// cost.
        /// </summary>
        public static IEnumerable<RenderPipelineAsset> GetRenderPipelines(RenderPipelineExportMode mode,
            IEnumerable<RenderPipelineAsset> customRenderPipelines)
        {
            switch (mode)
            {
                case RenderPipelineExportMode.CurrentActive:
                    // The one the recorder records (Recorder.RecordApplicationGlobalSettings), whatever the quality
                    // level overrides.
                    if (GraphicsSettings.defaultRenderPipeline != null)
                        yield return GraphicsSettings.defaultRenderPipeline;
                    break;
                case RenderPipelineExportMode.All:
                    if (GraphicsSettings.defaultRenderPipeline != null)
                        yield return GraphicsSettings.defaultRenderPipeline;
                    for (var qualityLevel = 0; qualityLevel < QualitySettings.count; qualityLevel++)
                    {
                        var qualityLevelRenderPipeline = QualitySettings.GetRenderPipelineAssetAt(qualityLevel);
                        if (qualityLevelRenderPipeline != null)
                            yield return qualityLevelRenderPipeline;
                    }

                    break;
                case RenderPipelineExportMode.Custom:
                    // Skip null (deleted/unassigned) refs so a stale selection can't break the build.
                    foreach (var renderPipelineAsset in customRenderPipelines)
                        if (renderPipelineAsset != null)
                            yield return renderPipelineAsset;
                    break;
            }
        }

        // Built-in resources cannot be bundled and would fail the build.
        private static bool IsBundleable(string path)
        {
            return path.StartsWith("Assets/", StringComparison.Ordinal) ||
                   path.StartsWith("Packages/", StringComparison.Ordinal);
        }

        internal static bool IsBuiltin(string path)
        {
            return path == BuiltinExtraResourcesPath || path == BuiltinResourcesPath;
        }
    }
}
