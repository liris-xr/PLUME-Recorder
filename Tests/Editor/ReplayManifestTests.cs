using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using PLUME.Core.Settings;
using PLUME.Editor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using UnityRuntimeGuid;

namespace Tests.Editor
{
    public class ReplayManifestTests
    {
        private const string Folder = "Assets/PLUME_ReplayManifestTests";
        private const string ScenePath = Folder + "/Scene.unity";
        private const string MissingScenePath = Folder + "/Missing.unity";
        private const string TexturePath = Folder + "/Texture.asset";
        private const string MaterialPath = Folder + "/Material.mat";

        private static readonly RenderPipelineAsset[] NoRenderPipelines = Array.Empty<RenderPipelineAsset>();

        // Where the particle export writes; removed after the tests if they created it.
        private static readonly string GeneratedFolder =
            ParticleSystemSettingsExporter.Folder[..ParticleSystemSettingsExporter.Folder.LastIndexOf('/')];

        private IReadOnlyList<AssetGuidRegistryEntry> _previousRegistryEntries;
        private readonly List<string> _generatedPaths = new();
        private bool _generatedFolderExisted;

        // Loaded when asserted: opening a scene may unload and reload them.
        private static Material Material => AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        private static Material BuiltinSkybox => AssetDatabase.GetBuiltinExtraResource<Material>("Default-Skybox.mat");

        // A scene whose renderer uses a project material and texture, with the built-in skybox, a scripted component
        // and a particle system.
        [SetUp]
        public void SetUp()
        {
            _previousRegistryEntries = AssetsGuidRegistry.GetOrCreate().Copy().GetAllEntries();
            _generatedFolderExisted = AssetDatabase.IsValidFolder(GeneratedFolder);

            if (!AssetDatabase.IsValidFolder(Folder))
                AssetDatabase.CreateFolder("Assets", "PLUME_ReplayManifestTests");
            var texture = new Texture2D(2, 2);
            AssetDatabase.CreateAsset(texture, TexturePath);
            AssetDatabase.CreateAsset(new Material(Shader.Find("Unlit/Texture")) { mainTexture = texture }, MaterialPath);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.skybox = BuiltinSkybox;
            new GameObject("Renderer").AddComponent<MeshRenderer>().sharedMaterial = Material;
            new GameObject("Image").AddComponent<Image>();
#if PARTICLE_SYSTEM_ENABLED
            new GameObject("Particles").AddComponent<ParticleSystem>();
#endif
            EditorSceneManager.SaveScene(scene, ScenePath);
            // Closed: a build opens its scenes.
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        }

        [TearDown]
        public void TearDown()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            AssetDatabase.DeleteAsset(Folder);
            foreach (var path in _generatedPaths)
                AssetDatabase.DeleteAsset(path);
            if (!_generatedFolderExisted)
                AssetDatabase.DeleteAsset(GeneratedFolder);

            var registry = AssetsGuidRegistry.GetOrCreate();
            registry.Clear();
            foreach (var entry in _previousRegistryEntries)
                registry.TryAdd(entry);
            registry.Commit();
            AssetDatabase.SaveAssets();
        }

        [Test]
        public void SelectedScenes_AreTheExistingOnes_OrElseTheActiveScene()
        {
            CollectionAssert.AreEqual(new[] { ScenePath },
                ReplayManifest.SelectScenePaths(new[] { MissingScenePath, ScenePath }));

            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            CollectionAssert.AreEqual(new[] { ScenePath }, ReplayManifest.SelectScenePaths(new[] { MissingScenePath }));
        }

        [Test]
        public void Manifest_HoldsTheExistingScenes_AndTheAssetsTheyUse()
        {
            var manifest = ReplayManifest.Compute(new[] { ScenePath, MissingScenePath }, NoRenderPipelines);

            CollectionAssert.AreEqual(new[] { ScenePath }, manifest.ScenePaths);
            CollectionAssert.Contains(manifest.Assets, Material);
            CollectionAssert.Contains(manifest.Assets, AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath));
            CollectionAssert.IsSubsetOf(new[] { MaterialPath, TexturePath }, manifest.BundledAssetPaths);

            // Registered but not bundled: the viewer has its own.
            CollectionAssert.Contains(manifest.Assets, BuiltinSkybox);
            CollectionAssert.DoesNotContain(manifest.BundledAssetPaths, AssetDatabase.GetAssetPath(BuiltinSkybox));

            // The replay binds scripted objects to its own scripts.
            CollectionAssert.IsEmpty(manifest.Assets.OfType<MonoScript>());
            Assert.IsFalse(manifest.BundledAssetPaths.Any(path => path.EndsWith(".cs")));
        }

        [Test]
        public void Manifest_HoldsTheExportedRenderPipelines_AndTheirDefaultMaterials()
        {
            var renderPipeline = GraphicsSettings.defaultRenderPipeline;
            Assume.That(renderPipeline, Is.Not.Null, "The project uses the built-in render pipeline.");

            var manifest = ReplayManifest.Compute(new[] { ScenePath }, new[] { renderPipeline });

            CollectionAssert.Contains(manifest.Assets, renderPipeline);
            CollectionAssert.Contains(manifest.BundledAssetPaths, AssetDatabase.GetAssetPath(renderPipeline));
            if (renderPipeline.defaultMaterial != null)
                CollectionAssert.Contains(manifest.Assets, renderPipeline.defaultMaterial);
        }

        [Test]
        public void ExportedRenderPipelines_AreTheRecordedOne_EveryOne_OrTheSelectedOnes()
        {
            // The recorder records the graphics default, whatever the quality level overrides.
            var recorded = GraphicsSettings.defaultRenderPipeline == null
                ? NoRenderPipelines
                : new[] { GraphicsSettings.defaultRenderPipeline };
            CollectionAssert.AreEqual(recorded,
                ReplayManifest.GetRenderPipelines(RenderPipelineExportMode.CurrentActive, NoRenderPipelines));

            var qualityLevels = Enumerable.Range(0, QualitySettings.count)
                .Select(QualitySettings.GetRenderPipelineAssetAt).Where(renderPipeline => renderPipeline != null);
            CollectionAssert.AreEqual(recorded.Concat(qualityLevels),
                ReplayManifest.GetRenderPipelines(RenderPipelineExportMode.All, NoRenderPipelines));

            var selected = recorded.Concat(qualityLevels).FirstOrDefault();
            Assume.That(selected, Is.Not.Null, "The project has no render pipeline asset.");
            CollectionAssert.AreEqual(new[] { selected },
                ReplayManifest.GetRenderPipelines(RenderPipelineExportMode.Custom, new[] { null, selected }));
        }

        [Test]
        public void Registry_RegistersAsBundledExactlyTheBundledAssets()
        {
            var manifest = ReplayManifest.Compute(new[] { ScenePath }, NoRenderPipelines);

            PlumeBuilder.UpdateAssetsRegistry(manifest);

            var entries = AssetsGuidRegistry.GetOrCreate().GetAllEntries();
            CollectionAssert.AreEquivalent(manifest.Assets, entries.Select(entry => entry.@object));
            Assert.IsTrue(entries.All(entry => !string.IsNullOrEmpty(entry.assetBundlePath)));
            var registeredAsBundled = entries.Select(entry => AssetDatabase.GetAssetPath(entry.@object))
                .Where(path => !ReplayManifest.IsBuiltin(path)).Distinct();
            CollectionAssert.AreEquivalent(manifest.BundledAssetPaths, registeredAsBundled);
        }

        // The GUID of a built-in asset is random: a new one at each build would make the records of a player differ
        // from its replay's.
        [Test]
        public void Registry_KeepsTheGuidsOfItsAssets()
        {
            var manifest = ReplayManifest.Compute(new[] { ScenePath }, NoRenderPipelines);
            var registry = AssetsGuidRegistry.GetOrCreate();

            PlumeBuilder.UpdateAssetsRegistry(manifest);
            Assert.IsTrue(registry.TryGetEntry(BuiltinSkybox, out var entry));
            var guid = entry.guid;
            PlumeBuilder.UpdateAssetsRegistry(manifest);

            Assert.IsTrue(registry.TryGetEntry(BuiltinSkybox, out entry));
            Assert.AreEqual(guid, entry.guid);
        }

        [Test]
        public void Build_FillsTheRegistries_ThenExportsTheParticleSystems_ThenBuildsTheBundle()
        {
            IReadOnlyCollection<string> bundleOnlyAssetPaths = null;

            PlumeBuilder.Build(new[] { ScenePath }, NoRenderPipelines, (manifest, extraAssetPaths) =>
            {
                // The scenes carry their registries into the bundle.
                Assert.IsTrue(AssetsGuidRegistry.GetOrCreate().TryGetEntry(Material, out _));
                bundleOnlyAssetPaths = extraAssetPaths;
                _generatedPaths.AddRange(extraAssetPaths);
                return manifest.BundledAssetPaths.Concat(extraAssetPaths).ToList();
            });

            Assert.IsNotNull(bundleOnlyAssetPaths, "The bundle was not built.");
#if PARTICLE_SYSTEM_ENABLED
            // Exported once the scene's registry holds the system: its copy is named by the system's GUID.
            var copies = AssetDatabase.LoadAssetAtPath<GameObject>(bundleOnlyAssetPaths.Single()).transform;
            Assert.AreEqual(1, copies.childCount);
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Assert.IsTrue(SceneGuidRegistry.GetOrCreate(scene).TryGetEntry(copies.GetChild(0).name, out var entry));
            Assert.IsInstanceOf<ParticleSystem>(entry.@object);
#endif
        }

        // What a player build does unless the recorder settings ask for the bundle too.
        [Test]
        public void UpdatingTheRegistries_FillsThemFromTheManifest_WithoutExportingNorBuildingTheBundle()
        {
            var manifest = PlumeBuilder.UpdateRegistries(new[] { ScenePath }, NoRenderPipelines);

            Assert.That(manifest.BundledAssetPaths, Does.Contain(MaterialPath));
            Assert.IsTrue(AssetsGuidRegistry.GetOrCreate().TryGetEntry(Material, out var entry));
            Assert.That(entry.assetBundlePath, Is.Not.Empty, "Registered as bundled, for the bundle built later.");
            if (!_generatedFolderExisted)
                Assert.IsFalse(AssetDatabase.IsValidFolder(GeneratedFolder), "The particle systems are exported.");
        }

        [Test]
        public void Build_Fails_WhenTheBundleLacksARegisteredAsset()
        {
            var exception = Assert.Throws<InvalidOperationException>(() =>
                PlumeBuilder.Build(new[] { ScenePath }, NoRenderPipelines, (manifest, extraAssetPaths) =>
                {
                    _generatedPaths.AddRange(extraAssetPaths);
                    return manifest.BundledAssetPaths.Where(path => path != MaterialPath).Concat(extraAssetPaths)
                        .ToList();
                }));

            StringAssert.Contains(MaterialPath, exception.Message);
        }

        [Test]
        public void Disagreements_AreTheRegisteredAssetsNotBundled_AndTheBundledAssetsNotRegistered()
        {
            var disagreements = PlumeBuilder.FindDisagreements(
                new[] { "Assets/Registered.mat", "Assets/Both.mat" },
                new[] { "Assets/Both.mat", "Assets/Bundled.mat", "Assets/BundleOnly.prefab" },
                new[] { "Assets/BundleOnly.prefab" });

            Assert.AreEqual(2, disagreements.Count);
            Assert.IsTrue(disagreements.Any(disagreement => disagreement.Contains("Assets/Registered.mat")));
            Assert.IsTrue(disagreements.Any(disagreement => disagreement.Contains("Assets/Bundled.mat")));
        }
    }
}
