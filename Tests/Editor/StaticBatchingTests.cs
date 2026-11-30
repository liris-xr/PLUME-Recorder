using System.Collections.Generic;
using NUnit.Framework;
using PLUME.Base.Module.Unity.MeshFilter;
using PLUME.Core.Object.SafeRef;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module;
using PLUME.Core.Settings;
using UnityEngine;
using UnityRuntimeGuid;
using Fixture = Tests.HooksFixture.HooksFixture;

namespace Tests.Editor
{
    /// <summary>
    /// Static batching replaces the meshes of the combined objects with a combined mesh, which is not an asset: their
    /// original meshes must be recorded instead.
    /// </summary>
    [TestFixture]
    public class StaticBatchingTests
    {
        private GameObject _root;

        // The test runner's scene, to which the test adds a registry.
        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(SceneGuidRegistry.GetOrCreate(_root.scene).gameObject);
            Object.DestroyImmediate(_root);
        }

        [Test]
        public void RuntimeCombine_KeepsTheOriginalMeshes()
        {
            var module = new MeshFilterRecorderModule();
            var ctx = new RecorderContext(new List<IRecorderModule> { module }.AsReadOnly(), new SafeRefProvider(),
                new FileSettingsProvider());
            ((IRecorderModule)module).Create(ctx);

            _root = new GameObject("root");
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube).GetComponent<MeshFilter>();
            var sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere).GetComponent<MeshFilter>();
            cube.transform.SetParent(_root.transform);
            sphere.transform.SetParent(_root.transform);
            var cubeMesh = cube.sharedMesh;
            var sphereMesh = sphere.sharedMesh;

            Fixture.CombineStaticBatch(_root);

            Assert.That(cube.GetComponent<Renderer>().isPartOfStaticBatch, Is.True);
            Assert.That(cube.sharedMesh, Is.Not.EqualTo(cubeMesh), "The mesh should be combined.");
            Assert.That(StaticBatchedMeshes.TryGetOriginalMesh(cube, out var original), Is.True);
            Assert.That(original, Is.EqualTo(cubeMesh));
            Assert.That(StaticBatchedMeshes.TryGetOriginalMesh(sphere, out original), Is.True);
            Assert.That(original, Is.EqualTo(sphereMesh));
            Assert.That(SceneGuidRegistry.GetOrCreate(_root.scene).name, Is.EqualTo("PLUME"));
        }
    }
}
