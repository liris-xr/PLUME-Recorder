using NUnit.Framework;
using UnityEngine;
using UnityRuntimeGuid;

namespace Tests.Editor
{
    public class AssetsGuidRegistryTests
    {
        // The registry, an asset of the project, only holds the project's assets: it does not grow with each recording.
        [Test]
        public void RuntimeAsset_IsNotAddedToTheRegistry()
        {
            var registry = AssetsGuidRegistry.GetOrCreate();
            var mesh = new Mesh();
            try
            {
                var entry = registry.GetOrCreateEntry(mesh);

                Assert.AreEqual("", entry.assetBundlePath);
                Assert.IsFalse(registry.TryGetEntry(mesh, out _));
            }
            finally
            {
                Object.DestroyImmediate(mesh);
            }
        }
    }
}
