#if PARTICLE_SYSTEM_ENABLED
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using PLUME.Core;
using UnityRuntimeGuid;
using Logger = PLUME.Core.Logger;

namespace PLUME.Editor
{
    /// <summary>
    /// Exports the settings of the particle systems placed in scenes, which no asset holds, for a player to
    /// re-simulate them. Each scene gets a prefab named by its GUID in <see cref="Folder"/>, holding one copy per
    /// system named by the system's GUID.
    /// </summary>
    public static class ParticleSystemSettingsExporter
    {
        public const string Folder = PlumeAssetFolders.Generated + "/ParticleSystems";

        /// <summary>Exports the systems of the given scenes and returns the paths of the exported prefabs.</summary>
        public static List<string> Export(IEnumerable<string> scenePaths)
        {
            var exported = new List<string>();
            var previewScene = EditorSceneManager.NewPreviewScene();

            try
            {
                foreach (var scenePath in scenePaths)
                {
                    var scene = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(scenePath);
                    var wasOpened = scene.isLoaded;

                    if (!wasOpened)
                        scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);

                    var path = Export(scene, previewScene);
                    if (path != null)
                        exported.Add(path);

                    if (!wasOpened)
                        EditorSceneManager.CloseScene(scene, true);
                }
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(previewScene);
            }

            return exported;
        }

        private static string Export(UnityEngine.SceneManagement.Scene scene,
            UnityEngine.SceneManagement.Scene previewScene)
        {
            var systems = new List<ParticleSystem>();
            foreach (var root in scene.GetRootGameObjects())
                systems.AddRange(root.GetComponentsInChildren<ParticleSystem>(true));

            if (systems.Count == 0)
                return null;

            var registry = SceneGuidRegistry.GetOrCreate(scene);
            var copies = new GameObject(registry.SceneGuid);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(copies, previewScene);

            foreach (var system in systems)
            {
                if (!registry.TryGetEntry(system, out var entry))
                {
                    Logger.LogWarning($"Particle system '{system.name}' in scene '{scene.name}' has no GUID yet " +
                                      "(enter play mode once to register it): it will not be replayed.");
                    continue;
                }

                var copy = new GameObject(entry.guid);
                copy.transform.SetParent(copies.transform, false);
                EditorUtility.CopySerialized(system, copy.AddComponent<ParticleSystem>());
                EditorUtility.CopySerialized(system.GetComponent<ParticleSystemRenderer>(),
                    copy.GetComponent<ParticleSystemRenderer>());
            }

            Directory.CreateDirectory(Folder);
            var path = $"{Folder}/{registry.SceneGuid}.prefab";
            PrefabUtility.SaveAsPrefabAsset(copies, path);
            Object.DestroyImmediate(copies);
            return path;
        }
    }
}
#endif
