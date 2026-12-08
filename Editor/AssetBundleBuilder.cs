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
using UnityEngine;
using CompressionLevel = System.IO.Compression.CompressionLevel;
using Logger = PLUME.Core.Logger;

namespace PLUME.Editor
{
    /// <summary>Builds the asset bundle of a <see cref="ReplayManifest"/>, which the viewer loads.</summary>
    internal static class AssetBundleBuilder
    {
        // Outside Assets/ so Unity doesn't re-import the built bundles as project assets.
        private static string AssetBundlesDir => Path.GetFullPath(Path.Join(Application.dataPath, "..", "AssetBundles"));
        private static string OutputPath => Path.Join(AssetBundlesDir, "plume_bundle/");
        private static string ZipOutputPath => Path.Join(AssetBundlesDir, "plume_bundle.zip");

        /// <summary>
        /// Builds the bundles of the manifest's scenes and assets, and of the extra assets, in the output folder.
        /// Building the scenes' bundle opens each scene: they must be saved, and are not restored.
        /// </summary>
        /// <returns>The paths of the assets the bundle holds, as written.</returns>
        internal static ICollection<string> Build(ReplayManifest manifest, IReadOnlyCollection<string> extraAssetPaths)
        {
            var assetPaths = manifest.BundledAssetPaths.Concat(extraAssetPaths).ToArray();
            var assetsBuild = new AssetBundleBuild
            {
                assetBundleName = "plume_assets",
                assetNames = assetPaths
            };

            var scenesBuild = new AssetBundleBuild
            {
                assetBundleName = "plume_scenes",
                assetNames = manifest.ScenePaths.ToArray()
            };

            var builds = new[] { assetsBuild, scenesBuild };
            const BuildAssetBundleOptions options = BuildAssetBundleOptions.ChunkBasedCompression;

            Directory.CreateDirectory(OutputPath);

            var bundledAssetPaths = new HashSet<string>();
            // Built for the viewer's platform without switching the editor's active build target, which would
            // reimport the project.
            var previousPostPacking = ContentPipeline.BuildCallbacks.PostPackingCallback;
            ContentPipeline.BuildCallbacks.PostPackingCallback = (parameters, dependencies, writeData) =>
            {
                ExcludeMissingScriptObjects(dependencies, writeData);
                AddSubAssetAddresses(writeData);
                bundledAssetPaths.UnionWith(writeData.WriteOperations.OfType<AssetBundleWriteOperation>()
                    .SelectMany(operation => operation.Info.bundleAssets)
                    .Select(asset => AssetDatabase.GUIDToAssetPath(asset.asset)));
                return previousPostPacking?.Invoke(parameters, dependencies, writeData) ?? ReturnCode.Success;
            };

            try
            {
                // Fails without throwing, logging why: the bundles of a previous build would be zipped.
                if (CompatibilityBuildPipeline.BuildAssetBundles(OutputPath, builds, options,
                        BuildTarget.StandaloneWindows64) == null)
                    throw new InvalidOperationException("The scriptable build pipeline failed to build the bundles.");

                WriteDiffusionProfileHashManifest(OutputPath, manifest.DiffusionProfilePaths);
                Logger.Log($"Asset bundle built in {OutputPath}.\n\nIncluded assets:\n{string.Join("\n", assetPaths)}" +
                           $"\n\nIncluded scenes:\n{string.Join("\n", manifest.ScenePaths)}");
            }
            finally
            {
                ContentPipeline.BuildCallbacks.PostPackingCallback = previousPostPacking;
            }

            return bundledAssetPaths;
        }

        /// <summary>Zips the built bundles for the viewer.</summary>
        internal static void Zip()
        {
            File.Delete(ZipOutputPath);
            // Bundle is already LZ4-compressed (ChunkBasedCompression); Deflate gains ~15%
            // but higher levels add <0.5% for ~2x the time. Fastest keeps the size, halves the zip.
            ZipFile.CreateFromDirectory(OutputPath, ZipOutputPath, CompressionLevel.Fastest, false);
            Logger.Log($"Asset bundle zipped at {ZipOutputPath}.");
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
        private static void WriteDiffusionProfileHashManifest(string outputPath,
            IEnumerable<string> diffusionProfilePaths)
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
    }
}