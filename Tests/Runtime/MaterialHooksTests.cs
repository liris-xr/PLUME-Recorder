using System.Collections.Generic;
using NUnit.Framework;
using PLUME.Base.Hooks;
using UnityEngine;
using Fixture = Tests.HooksFixture.HooksFixture;

namespace Tests.Runtime
{
    /// <summary>
    /// Material instantiation through the hooks, in play mode where <c>renderer.material</c> is the regular use.
    /// </summary>
    public class MaterialHooksTests
    {
        [Test]
        public void ChangingAMaterial_InAnotherAssembly_NotifiesItsCreationAndChanges()
        {
            var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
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
                Object.Destroy(cube);
            }

            Assert.That(created.FindAll(c => c.Item1 == instance), Is.EqualTo(new[] { (instance, (Object)shared) }),
                "Instantiated once from the shared material.");
            Assert.That(changed.FindAll(m => m == instance), Has.Count.EqualTo(2));
            Object.Destroy(instance);
        }
    }
}
