using System.Linq;
using NUnit.Framework;
using UnityEditor;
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

        // Sub-assets of a file share its GUID, and can share their type and name: their local file ids tell them apart.
        [Test]
        public void SubAssetsSharingTheirName_AreToldApartByTheirLocalFileId()
        {
            const string path = "Assets/PLUME_RegistryTest.asset";
            AssetDatabase.CreateAsset(new Mesh { name = "Main" }, path);
            try
            {
                AssetDatabase.AddObjectToAsset(new Mesh { name = "Part" }, path);
                AssetDatabase.AddObjectToAsset(new Mesh { name = "Part" }, path);
                AssetDatabase.SaveAssets();

                var registry = AssetsGuidRegistry.GetOrCreate();
                var parts = AssetDatabase.LoadAllAssetsAtPath(path).Where(asset => asset.name == "Part")
                    .Select(registry.GetOrCreateEntry).ToArray();

                Assert.AreEqual(2, parts.Length);
                Assert.AreEqual(parts[0].guid, parts[1].guid);
                Assert.AreEqual(parts[0].assetBundlePath, parts[1].assetBundlePath);
                Assert.AreNotEqual(parts[0].localFileId, parts[1].localFileId);
                foreach (var part in parts)
                {
                    AssetDatabase.TryGetGUIDAndLocalFileIdentifier(part.@object, out _, out long localFileId);
                    Assert.AreEqual(localFileId, part.localFileId);
                }
            }
            finally
            {
                AssetDatabase.DeleteAsset(path);
            }
        }
    }
}
