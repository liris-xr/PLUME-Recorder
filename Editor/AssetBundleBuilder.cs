using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Content;
using UnityEditor.Build.Pipeline;
using UnityEditor.Build.Pipeline.Interfaces;
using UnityEditor.Build.Pipeline.WriteTypes;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using PLUME.Core.Settings;
using PLUME.Editor.Core.Settings;
using CompressionLevel = System.IO.Compression.CompressionLevel;
using Logger = PLUME.Core.Logger;

namespace PLUME.Editor
{
    public static class AssetBundleBuilder
    {
        /// <summary>
        /// Builds the bundle of the scenes in the build settings (or the active scene) and the assets they need.
        /// Computing the scenes' dependencies and building their bundle open each scene: unsaved changes are saved
        /// first, with the user's consent, and the editor's scenes are restored afterwards.
        /// </summary>
        /// <returns>Whether the bundle was built.</returns>
        public static bool BuildAssetBundle()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                Logger.LogWarning("Asset bundle not built: the modified scenes were not saved.");
                return false;
            }

            var sceneSetup = EditorSceneManager.GetSceneManagerSetup();
            try
            {
                BuildAssetBundleOpeningScenes();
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

        private static void BuildAssetBundleOpeningScenes()
        {
            var enabledScenePaths = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToList();

            // Computing the dependencies of a scene that no longer exists crashes the editor.
            var missingScenePaths = enabledScenePaths
                .Where(path => string.IsNullOrEmpty(
                    AssetDatabase.AssetPathToGUID(path, AssetPathToGUIDOptions.OnlyExistingAssets)))
                .ToList();
            if (missingScenePaths.Count > 0)
                Logger.LogWarning("Skipping the scenes of the build settings that do not exist: " +
                                  string.Join(", ", missingScenePaths));

            var scenePaths = enabledScenePaths.Except(missingScenePaths)
                .DefaultIfEmpty(SceneManager.GetActiveScene().path).ToArray();

            var buildSettings = new BuildSettings
            {
                target = BuildTarget.StandaloneWindows64,
                buildFlags = ContentBuildFlags.None,
                group = BuildTargetGroup.Standalone,
                subtarget = (int)StandaloneBuildSubtarget.Player
            };
            var buildUsageTagSet = new BuildUsageTagSet();
            var usageCache = new BuildUsageCache();

            var assetsPaths = new HashSet<string>();

            foreach (var scenePath in scenePaths)
            {
                var sceneDependencyInfo = ContentBuildInterface.CalculatePlayerDependenciesForScene(scenePath,
                    buildSettings, buildUsageTagSet, usageCache, DependencyType.DefaultDependencies);

                foreach (var obj in sceneDependencyInfo.referencedObjects)
                {
                    if (obj.fileType is FileType.NonAssetType)
                        continue;
                    var assetPath = AssetDatabase.GUIDToAssetPath(obj.guid);
                    if (string.IsNullOrEmpty(assetPath))
                        continue;

                    // Never bundle MonoScript assets: the replay side binds scripted objects by
                    // assembly/class name using its own compiled assemblies. Explicitly bundling a
                    // script redirects m_Script of ScriptableObjects in the same bundle to the bundled
                    // MonoScript, which fails to resolve at load time and silently drops the object
                    // (observed with VolumeProfile when VolumeProfile.cs was bundled).
                    if (AssetDatabase.GetMainAssetTypeAtPath(assetPath) == typeof(MonoScript))
                        continue;

                    assetsPaths.Add(assetPath);

                    // TODO: if referencing a file nested in a prefab, add the full prefab
                }
            }

#if PARTICLE_SYSTEM_ENABLED
            assetsPaths.UnionWith(ParticleSystemSettingsExporter.Export(scenePaths));
#endif

            // Bundling a render pipeline asset drags in its whole shader-variant set — the dominant
            // build cost. Only include the ones the user asked for (default: the active pipeline).
            var recorderSettings = SettingsEditor.GetSettings<RecorderSettings>();
            var exportedRenderPipelineAssets = GetRenderPipelineAssetsToExport(recorderSettings).ToList();
            foreach (var renderPipelineAsset in exportedRenderPipelineAssets)
            {
                AddBundleableAsset(assetsPaths, renderPipelineAsset);

                // Objects created at runtime (e.g. GameObject.CreatePrimitive) use the pipeline's default materials,
                // which no scene references.
                foreach (var defaultMaterial in new[]
                         {
                             renderPipelineAsset.defaultMaterial, renderPipelineAsset.defaultParticleMaterial,
                             renderPipelineAsset.defaultLineMaterial, renderPipelineAsset.defaultTerrainMaterial,
                             renderPipelineAsset.defaultUIMaterial
                         })
                    AddBundleableAsset(assetsPaths, defaultMaterial);
            }

            var exportedRenderPipelineNames = exportedRenderPipelineAssets.Count > 0
                ? string.Join(", ", exportedRenderPipelineAssets.Select(rp => rp.name))
                : "(none)";
            Logger.Log($"Building asset bundle. Render pipeline export mode: {recorderSettings.RenderPipelineExport}. " +
                       $"Exporting render pipeline assets: {exportedRenderPipelineNames}.");

#if HDRP_ENABLED
            // HDRP applies its default volume profile (sky, exposure...) to every scene, which none references.
            AddBundleableAsset(assetsPaths,
                PLUME.Base.Module.Unity.HDRP.HDRPGlobalSettingsRecorderModule.GetDefaultVolumeProfile());
#endif

#if URP_ENABLED
            var urpGlobalSettings = GraphicsSettings.GetSettingsForRenderPipeline<UnityEngine.Rendering.Universal.UniversalRenderPipeline>();
            if (urpGlobalSettings != null)
            {
                var urpGlobalSettingsPath = AssetDatabase.GetAssetPath(urpGlobalSettings);
                if (!string.IsNullOrEmpty(urpGlobalSettingsPath))
                    assetsPaths.Add(urpGlobalSettingsPath);
            }
#endif

            // HDRP references diffusion profiles by a baked GUID/hash rather than an object reference, so the scene
            // dependency walk above never includes them. Without the profile assets in the bundle, subsurface
            // materials (e.g. skin) fall back to the neutral profile and render bright red on replay. Add every
            // project diffusion profile explicitly. Queried by type name so no HDRP assembly reference is needed;
            // a no-op for non-HDRP projects (no such assets exist).
            var diffusionProfilePaths = new List<string>();
            foreach (var diffusionProfileGuid in AssetDatabase.FindAssets("t:DiffusionProfileSettings", new[] { "Assets" }))
            {
                var diffusionProfilePath = AssetDatabase.GUIDToAssetPath(diffusionProfileGuid);
                if (string.IsNullOrEmpty(diffusionProfilePath))
                    continue;
                assetsPaths.Add(diffusionProfilePath);
                diffusionProfilePaths.Add(diffusionProfilePath);
            }

            var assetsBuild = new AssetBundleBuild
            {
                assetBundleName = "plume_assets",
                assetNames = assetsPaths.ToArray()
            };

            var scenesBuild = new AssetBundleBuild
            {
                assetBundleName = "plume_scenes",
                assetNames = scenePaths.ToArray()
            };

            // Output outside Assets/ so Unity doesn't re-import the built bundles as project assets.
            var assetBundlesDir = Path.GetFullPath(Path.Join(Application.dataPath, "..", "AssetBundles"));
            var outputPath = Path.Join(assetBundlesDir, "plume_bundle/");
            var zipOutputPath = Path.Join(assetBundlesDir, "plume_bundle.zip");
            var builds = new[] { assetsBuild, scenesBuild };
            const BuildAssetBundleOptions options = BuildAssetBundleOptions.ChunkBasedCompression;

            Directory.CreateDirectory(outputPath);

            // Built for the viewer's platform without switching the editor's active build target, which would
            // reimport the project.
            var previousPostPacking = ContentPipeline.BuildCallbacks.PostPackingCallback;
            ContentPipeline.BuildCallbacks.PostPackingCallback = (parameters, dependencies, writeData) =>
            {
                ExcludeMissingScriptObjects(dependencies, writeData);
                AddSubAssetAddresses(writeData);
                return previousPostPacking?.Invoke(parameters, dependencies, writeData) ?? ReturnCode.Success;
            };

            try
            {
                // Fails without throwing, logging why: the bundles of a previous build would be zipped.
                if (CompatibilityBuildPipeline.BuildAssetBundles(outputPath, builds, options,
                        BuildTarget.StandaloneWindows64) == null)
                    throw new InvalidOperationException("The scriptable build pipeline failed to build the bundles.");

                WriteDiffusionProfileHashManifest(outputPath, diffusionProfilePaths);

                File.Delete(zipOutputPath);
                // Bundle is already LZ4-compressed (ChunkBasedCompression); Deflate gains ~15%
                // but higher levels add <0.5% for ~2x the time. Fastest keeps the size, halves the zip.
                ZipFile.CreateFromDirectory(outputPath, zipOutputPath, CompressionLevel.Fastest, false);
                Logger.Log(
                    $"Asset bundle built at {zipOutputPath}.\n\nIncluded assets:\n{string.Join("\n", assetsPaths)}\n\nIncluded scenes:\n{string.Join("\n ", scenePaths)}");
            }
            finally
            {
                ContentPipeline.BuildCallbacks.PostPackingCallback = previousPostPacking;
            }
        }

        /// <summary>
        /// Leaves out of the bundles the scripted objects whose script the project lacks, e.g. the editor-only version
        /// sub-asset that an uninstalled render pipeline's editor added to a material, or the clips of an uninstalled
        /// package in a timeline. The build leaves out the editor-only objects whose script exists, but cannot tell
        /// these apart, so it would bundle them without a script, and loading the bundle would log "The referenced
        /// script on this Behaviour is missing!" for each. They are left out of what is written rather than of the
        /// dependencies, from which the build derives the sub-asset list and expects to find every sub-asset. The
        /// references to them are written as null.
        /// </summary>
        private static void ExcludeMissingScriptObjects(IDependencyData dependencies, IWriteData writeData)
        {
            var missingScriptObjects = new HashSet<ObjectIdentifier>(writeData.WriteOperations
                .SelectMany(operation => operation.Command.serializeObjects)
                .Select(info => info.serializationObject).Where(HasMissingScript));
            if (missingScriptObjects.Count == 0)
                return;

            // Logged before the reference lists below, which the dependencies share, are filtered.
            var referencedObjectsByFile = dependencies.AssetInfo
                .Select(asset => (file: asset.Key, objects: asset.Value.referencedObjects.AsEnumerable()))
                .Concat(dependencies.SceneInfo
                    .Select(scene => (file: scene.Key, objects: scene.Value.referencedObjects.AsEnumerable())))
                .ToList();
            var lines = new List<string>();
            foreach (var objectId in missingScriptObjects)
            {
                var referencingPaths = referencedObjectsByFile
                    .Where(entry => entry.file != objectId.guid && entry.objects.Contains(objectId))
                    .Select(entry => AssetDatabase.GUIDToAssetPath(entry.file.ToString())).ToList();
                var line = $"{AssetDatabase.GUIDToAssetPath(objectId.guid.ToString())} (local file id " +
                           $"{objectId.localIdentifierInFile})";
                if (referencingPaths.Count > 0)
                    line += $", referenced by {string.Join(", ", referencingPaths)}";
                lines.Add(line);
            }

            Logger.LogWarning("Objects whose script is missing are left out of the asset bundle, and the references " +
                              $"to them are replayed as null:\n{string.Join("\n", lines)}");

            foreach (var operation in writeData.WriteOperations)
            {
                operation.Command.serializeObjects.RemoveAll(info => missingScriptObjects.Contains(info.serializationObject));
                if (operation is not AssetBundleWriteOperation assetBundleOperation)
                    continue;
                foreach (var asset in assetBundleOperation.Info.bundleAssets)
                {
                    asset.includedObjects.RemoveAll(missingScriptObjects.Contains);
                    asset.referencedObjects.RemoveAll(missingScriptObjects.Contains);
                }
            }

            // The writer writes every object its reference map places in its file, not only the serialized ones.
            var writtenObjects = writeData.WriteOperations
                .SelectMany(operation => operation.Command.serializeObjects)
                .Select(info => info.serializationObject).ToArray();
            foreach (var operation in writeData.WriteOperations)
                operation.ReferenceMap.FilterToSubset(writtenObjects);
        }

        // A scripted object's serialized types include its script class: only the native MonoBehaviour, it has none.
        private static bool HasMissingScript(ObjectIdentifier objectId)
        {
            var types = ContentBuildInterface.GetTypesForObject(objectId);
            return types.Length == 1 && types[0] == typeof(MonoBehaviour);
        }

        /// <summary>
        /// Every asset the bundle can load, sub-assets included, also at the address "&lt;file GUID&gt;/&lt;local file
        /// id&gt;": the record identifies its assets so, which tells apart the sub-assets of a file sharing their type
        /// and name (e.g. the meshes of a model), and the viewer loads just that asset.
        /// </summary>
        private static void AddSubAssetAddresses(IWriteData writeData)
        {
            if (writeData is not IBundleWriteData bundleWriteData)
                return;

            foreach (var operation in bundleWriteData.WriteOperations.OfType<AssetBundleWriteOperation>())
            {
                var assets = operation.Info.bundleAssets;
                foreach (var asset in assets.Where(asset => asset.includedObjects.Count > 0).ToList())
                {
                    var loaded = asset.includedObjects[0];
                    assets.Add(new AssetLoadInfo
                    {
                        asset = asset.asset,
                        address = $"{loaded.guid}/{loaded.localIdentifierInFile}",
                        includedObjects = asset.includedObjects,
                        referencedObjects = asset.referencedObjects
                    });
                }
            }
        }

        /// <summary>
        /// Adds an asset (null or not, built-in or not) only if it is a project or package asset: built-in resources
        /// cannot be bundled and would fail the build.
        /// </summary>
        private static void AddBundleableAsset(HashSet<string> assetsPaths, UnityEngine.Object asset)
        {
            if (asset == null)
                return;

            var path = AssetDatabase.GetAssetPath(asset);
            if (path.StartsWith("Assets/", StringComparison.Ordinal) ||
                path.StartsWith("Packages/", StringComparison.Ordinal))
                assetsPaths.Add(path);
        }

        [Serializable]
        private class DiffusionProfileHashManifest
        {
            public List<DiffusionProfileHashEntry> entries = new();
        }

        [Serializable]
        private class DiffusionProfileHashEntry
        {
            public string name;

            // Bundle path, so that the viewer loads the profiles alone.
            public string path;

            // 0 when unknown.
            public uint hash;
        }

        /// <summary>
        /// Writes a manifest of every bundled diffusion profile next to the bundles (zipped with them), even when
        /// there is none, so that the viewer loads exactly these: loading every asset of a type deserializes every
        /// scripted asset, including those whose scripts the viewer lacks. HDRP derives a profile's hash from its
        /// asset GUID in the editor and bakes that value into materials, but when the viewer loads the profile from
        /// the bundle in the editor, HDRP re-derives the hash from the (nonexistent) AssetDatabase path and zeroes it,
        /// breaking the material-to-profile match (skin renders red). The viewer restores the hashes from this
        /// manifest after loading.
        /// The in-memory hash is read here (not the serialized one), which is always the GUID-derived value the
        /// materials were baked with, even if the profile asset was never saved after its hash was computed.
        /// </summary>
        private static void WriteDiffusionProfileHashManifest(string outputPath, List<string> diffusionProfilePaths)
        {
            var settingsType = Type.GetType(
                "UnityEngine.Rendering.HighDefinition.DiffusionProfileSettings, Unity.RenderPipelines.HighDefinition.Runtime");
            if (settingsType == null)
                return;

            var profileField = settingsType.GetField("profile",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public |
                System.Reflection.BindingFlags.NonPublic);

            var manifest = new DiffusionProfileHashManifest();

            foreach (var path in diffusionProfilePaths)
            {
                var settings = AssetDatabase.LoadAssetAtPath(path, settingsType);
                if (settings == null) continue;

                var diffusionProfile = profileField?.GetValue(settings);
                var hashField = diffusionProfile?.GetType().GetField("hash",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public |
                    System.Reflection.BindingFlags.NonPublic);
                var hash = hashField?.GetValue(diffusionProfile) as uint? ?? 0;

                if (hash == 0)
                    Logger.LogWarning($"Diffusion profile '{settings.name}' ({path}) has hash 0 at build time; " +
                                      "subsurface materials using it will not match it on replay.");

                manifest.entries.Add(new DiffusionProfileHashEntry { name = settings.name, path = path, hash = hash });
            }

            var manifestPath = Path.Join(outputPath, "plume_diffusion_hashes.json");
            File.WriteAllText(manifestPath, JsonUtility.ToJson(manifest, true));
            Logger.Log($"Wrote diffusion profile hash manifest with {manifest.entries.Count} entries to {manifestPath}.");
        }

        private static IEnumerable<RenderPipelineAsset> GetRenderPipelineAssetsToExport(RecorderSettings settings)
        {
            switch (settings.RenderPipelineExport)
            {
                case RenderPipelineExportMode.CurrentActive:
                    if (GraphicsSettings.currentRenderPipeline != null)
                        yield return GraphicsSettings.currentRenderPipeline;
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
                    foreach (var renderPipelineAsset in settings.CustomRenderPipelineAssets)
                        if (renderPipelineAsset != null)
                            yield return renderPipelineAsset;
                    break;
            }
        }
    }
}