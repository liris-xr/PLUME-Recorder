using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using PLUME.Base.Hooks;
using UnityEngine;
using UnityEngine.TestTools;
using Fixture = Tests.HooksFixture.HooksFixture;

namespace Tests.Editor
{
    /// <summary>
    /// End-to-end check of the hooks IL post-processor: calls compiled in another assembly must reach the hooks.
    /// </summary>
    [TestFixture]
    public class HooksInjectionTests
    {
        private readonly List<Object> _created = new();

        [TearDown]
        public void TearDown()
        {
            foreach (var obj in _created)
                Object.DestroyImmediate(obj);
            _created.Clear();
        }

        [Test]
        public void ChangingAMaterial_InAnotherAssembly_NotifiesItsCreationAndChanges()
        {
            // Unity logs an error for renderer.material in edit mode, the instance being destroyed by the test.
            LogAssert.ignoreFailingMessages = true;
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            _created.Add(cube);
            var renderer = cube.GetComponent<Renderer>();
            var shared = renderer.sharedMaterial;
            // The render pipeline changes its own materials meanwhile: only the fixture's material is checked.
            var created = new List<(Material, Object)>();
            var changed = new List<Material>();
            void OnCreated(Material material, Object source) => created.Add((material, source));
            void OnPropertyChanged(Material material, int nameId) => changed.Add(material);

            MaterialHooks.OnCreated += OnCreated;
            MaterialHooks.OnPropertyChanged += OnPropertyChanged;
            Material instance;
            try
            {
                instance = Fixture.ChangeMaterial(renderer);
            }
            finally
            {
                MaterialHooks.OnCreated -= OnCreated;
                MaterialHooks.OnPropertyChanged -= OnPropertyChanged;
            }

            Assert.That(created.FindAll(c => c.Item1 == instance), Is.EqualTo(new[] { (instance, (Object)shared) }),
                "Instantiated once from the shared material.");
            Assert.That(changed.FindAll(m => m == instance), Has.Count.EqualTo(2));
            Object.DestroyImmediate(instance);
        }

        [Test]
        public void CreatingGameObjects_InAnotherAssembly_NotifiesEveryCreation()
        {
            // Instantiate notifies the root once per Transform in the hierarchy, so compare objects, not calls.
            var notified = new HashSet<GameObject>();
            void OnCreated(GameObject go) => notified.Add(go);

            GameObjectHooks.OnCreated += OnCreated;
            try
            {
                _created.AddRange(Fixture.CreateGameObjects());
            }
            finally
            {
                GameObjectHooks.OnCreated -= OnCreated;
            }

            Assert.AreEqual(Fixture.CreatedGameObjectsCount, _created.Count);
            CollectionAssert.IsSubsetOf(_created, notified);
        }

#if PLUME_INSTANTIATE_ASYNC
        [Test]
        public void InstantiatingWithSceneOrParameters_InAnotherAssembly_NotifiesEveryCreation()
        {
            var original = new GameObject("original");
            _created.Add(original);
            var notified = new HashSet<GameObject>();
            void OnCreated(GameObject go) => notified.Add(go);

            GameObjectHooks.OnCreated += OnCreated;
            try
            {
                _created.AddRange(Fixture.InstantiateWithParameters(original, original.scene));
            }
            finally
            {
                GameObjectHooks.OnCreated -= OnCreated;
            }

            Assert.AreEqual(4, _created.Count);
            CollectionAssert.IsSubsetOf(_created.GetRange(1, 3), notified);
        }

        [Test]
        public void InstantiatingAsynchronously_InAnotherAssembly_NotifiesTheInstancesOnCompletion()
        {
            var original = new GameObject("original");
            _created.Add(original);
            var notified = new HashSet<GameObject>();
            void OnCreated(GameObject go) => notified.Add(go);

            GameObjectHooks.OnCreated += OnCreated;
            try
            {
                var operation = Fixture.InstantiateAsync(original, 2);
                operation.WaitForCompletion();
                _created.AddRange(operation.Result);
            }
            finally
            {
                GameObjectHooks.OnCreated -= OnCreated;
            }

            Assert.AreEqual(3, _created.Count);
            CollectionAssert.IsSubsetOf(_created.GetRange(1, 2), notified);
        }
#endif

        [Test]
        public void AddingComponents_InAnotherAssembly_NotifiesGenericAndNonGenericCalls()
        {
            var go = new GameObject();
            _created.Add(go);
            var notified = new HashSet<Component>();
            void OnComponentAdded(GameObject target, Component component) => notified.Add(component);

            GameObjectHooks.OnComponentAdded += OnComponentAdded;
            try
            {
                Fixture.AddComponents(go);
            }
            finally
            {
                GameObjectHooks.OnComponentAdded -= OnComponentAdded;
            }

            Assert.That(notified, Does.Contain(go.GetComponent<BoxCollider>()));
            Assert.That(notified, Does.Contain(go.GetComponent<SphereCollider>()));
        }

        // Unity's UI package is compiled in the project: its calls to Unity are hooked, e.g. masks creating their
        // stencil materials.
        [Test]
        public void CreatingAStencilMaterial_InUnityUI_NotifiesTheCreation()
        {
            var baseMaterial = new Material(Shader.Find("UI/Default"));
            var created = new List<Material>();
            void OnCreated(Material material, Object source) => created.Add(material);

            MaterialHooks.OnCreated += OnCreated;
            Material stencilMaterial = null;
            try
            {
                stencilMaterial = UnityEngine.UI.StencilMaterial.Add(baseMaterial, 1,
                    UnityEngine.Rendering.StencilOp.Replace, UnityEngine.Rendering.CompareFunction.Always,
                    UnityEngine.Rendering.ColorWriteMask.All);
            }
            finally
            {
                MaterialHooks.OnCreated -= OnCreated;
                UnityEngine.UI.StencilMaterial.Remove(stencilMaterial);
                Object.DestroyImmediate(baseMaterial);
            }

            Assert.That(created, Does.Contain(stencilMaterial));
        }

        [Test]
        public void CallingStateChangingMethods_NotifiesTheChanges()
        {
            var go = new GameObject("changed", typeof(Camera), typeof(LODGroup));
            var other = new GameObject("other", typeof(Camera));
            _created.Add(go);
            _created.Add(other);
            var changed = new List<Object>();
            void OnChanged(Object obj) => changed.Add(obj);

            ChangeHooks.OnChanged += OnChanged;
            try
            {
                Fixture.CopyCamera(go.GetComponent<Camera>(), other.GetComponent<Camera>());
                Fixture.RecalculateBounds(go.GetComponent<LODGroup>());
            }
            finally
            {
                ChangeHooks.OnChanged -= OnChanged;
            }

            Assert.That(changed, Is.EqualTo(new Object[] { go.GetComponent<Camera>(), go.GetComponent<LODGroup>() }));
        }

        [Test]
        public void CreatingAMesh_NotifiesItsCreationAndChange()
        {
            var created = new List<Mesh>();
            var changed = new List<Mesh>();
            void OnCreated(Mesh mesh, Mesh source) => created.Add(mesh);
            void OnChanged(Mesh mesh) => changed.Add(mesh);

            MeshHooks.OnCreated += OnCreated;
            MeshHooks.OnChanged += OnChanged;
            Mesh mesh;
            try
            {
                mesh = Fixture.CreateMesh(new[] { Vector3.zero, Vector3.one, Vector3.up });
                _created.Add(mesh);
            }
            finally
            {
                MeshHooks.OnCreated -= OnCreated;
                MeshHooks.OnChanged -= OnChanged;
            }

            Assert.That(created, Is.EqualTo(new[] { mesh }));
            Assert.That(changed, Is.EqualTo(new[] { mesh }));
        }

        // Generic changing methods are not notified, but must still run.
        [Test]
        public void SettingVerticesFromANativeArray_SetsThem()
        {
            var mesh = new Mesh();
            _created.Add(mesh);

            Fixture.SetVerticesFromNativeArray(mesh, new[] { Vector3.zero, Vector3.one, Vector3.up });

            Assert.AreEqual(3, mesh.vertexCount);
        }

        [Test]
        public void NewGameObject_NotifiesItsTransform()
        {
            var notified = new List<Component>();
            void OnComponentAdded(GameObject target, Component component) => notified.Add(component);

            GameObjectHooks.OnComponentAdded += OnComponentAdded;
            GameObject go;
            try
            {
                go = Fixture.CreateEmpty();
                _created.Add(go);
            }
            finally
            {
                GameObjectHooks.OnComponentAdded -= OnComponentAdded;
            }

            Assert.That(notified, Is.EqualTo(new Component[] { go.transform }));
        }

        [Test]
        public void InstantiatingAComponent_NotifiesItsWholeHierarchy()
        {
            var original = new GameObject("original", typeof(BoxCollider));
            new GameObject("child").transform.SetParent(original.transform);
            _created.Add(original);
            var created = new List<GameObject>();
            void OnCreated(GameObject go) => created.Add(go);

            GameObjectHooks.OnCreated += OnCreated;
            try
            {
                var clone = Fixture.InstantiateComponent(original.GetComponent<BoxCollider>());
                _created.Add(clone.gameObject);
            }
            finally
            {
                GameObjectHooks.OnCreated -= OnCreated;
            }

            Assert.That(created.ConvertAll(go => go.name), Does.Contain("original(Clone)").And.Contain("child"));
        }

        [Test]
        public void DestroyingAGameObject_NotifiesItsInactiveChildren()
        {
            var parent = new GameObject("parent");
            var child = new GameObject("child");
            child.transform.SetParent(parent.transform);
            child.SetActive(false);
            var destroyed = new List<Object>();
            void OnBeforeDestroyed(Object obj, bool immediate) => destroyed.Add(obj);

            ObjectHooks.OnBeforeDestroyed += OnBeforeDestroyed;
            try
            {
                Fixture.DestroyThroughMethodGroup(parent);
            }
            finally
            {
                ObjectHooks.OnBeforeDestroyed -= OnBeforeDestroyed;
            }

            Assert.That(destroyed.Count(obj => obj is GameObject), Is.EqualTo(2));
        }

        [Test]
        public void SettingActive_ThroughMethodGroup_NotifiesTheChange()
        {
            var go = new GameObject();
            _created.Add(go);
            var notified = 0;
            void OnActiveChanged(GameObject target, bool active) => notified++;

            GameObjectHooks.OnActiveChanged += OnActiveChanged;
            try
            {
                Fixture.SetActiveThroughMethodGroup(go, false);
            }
            finally
            {
                GameObjectHooks.OnActiveChanged -= OnActiveChanged;
            }

            Assert.IsFalse(go.activeSelf);
            Assert.AreEqual(1, notified);
        }

        [Test]
        public void Destroying_ThroughStaticMethodGroup_NotifiesTheDestruction()
        {
            var go = new GameObject();
            var notified = false;
            void OnBeforeDestroyed(Object obj, bool immediate) => notified |= obj == go;

            ObjectHooks.OnBeforeDestroyed += OnBeforeDestroyed;
            try
            {
                Fixture.DestroyThroughMethodGroup(go);
            }
            finally
            {
                ObjectHooks.OnBeforeDestroyed -= OnBeforeDestroyed;
            }

            Assert.IsTrue(go == null);
            Assert.IsTrue(notified);
        }

        // Calls built through reflection have no call site to rewrite: the reflection APIs themselves are redirected.
        [TestCase("CreateDelegate")]
        [TestCase("BoundDelegate")]
        [TestCase("Invoke")]
        [TestCase("Expression")]
        public void SettingActive_ThroughReflection_NotifiesTheChange(string path)
        {
            var go = new GameObject();
            _created.Add(go);
            var notified = 0;
            void OnActiveChanged(GameObject target, bool active) => notified++;

            GameObjectHooks.OnActiveChanged += OnActiveChanged;
            try
            {
                switch (path)
                {
                    case "CreateDelegate": Fixture.SetActiveThroughCreateDelegate(go, false); break;
                    case "BoundDelegate": Fixture.SetActiveThroughBoundDelegate(go, false); break;
                    case "Invoke": Fixture.SetActiveThroughInvoke(go, false); break;
                    case "Expression": Fixture.SetActiveThroughExpression(go, false); break;
                }
            }
            finally
            {
                GameObjectHooks.OnActiveChanged -= OnActiveChanged;
            }

            Assert.IsFalse(go.activeSelf);
            Assert.AreEqual(1, notified);
        }
    }
}