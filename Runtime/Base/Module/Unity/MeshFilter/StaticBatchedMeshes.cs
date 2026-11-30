using System.Collections.Generic;
using UnityEngine;
using UnityRuntimeGuid;

namespace PLUME.Base.Module.Unity.MeshFilter
{
    /// <summary>
    /// The meshes that the mesh filters of a scene had before static batching replaced them with a combined mesh,
    /// which is not an asset and holds the geometry of the whole batch. Added to the scene's PLUME game object when
    /// its meshes are about to be combined (scene build, entering play mode, runtime combine), never saved in the
    /// scene file.
    /// </summary>
    [AddComponentMenu("")]
    public class StaticBatchedMeshes : MonoBehaviour
    {
        [SerializeField] private List<UnityEngine.MeshFilter> meshFilters = new();
        [SerializeField] private List<Mesh> meshes = new();

        // Built on the first lookup from the serialized lists.
        private Dictionary<UnityEngine.MeshFilter, Mesh> _originalMeshes;

        /// <summary>The mesh of <paramref name="meshFilter"/> before static batching, if it was combined.</summary>
        public static bool TryGetOriginalMesh(UnityEngine.MeshFilter meshFilter, out Mesh mesh)
        {
            mesh = null;
            return meshFilter.TryGetComponent<UnityEngine.Renderer>(out var renderer) && renderer.isPartOfStaticBatch &&
                   SceneGuidRegistry.GetOrCreate(meshFilter.gameObject.scene)
                       .TryGetComponent<StaticBatchedMeshes>(out var originalMeshes) &&
                   originalMeshes.TryGet(meshFilter, out mesh);
        }

        /// <summary>Saves the meshes of mesh filters about to be combined.</summary>
        public static void Capture(IEnumerable<UnityEngine.MeshFilter> meshFilters)
        {
            foreach (var meshFilter in meshFilters)
            {
                // Already combined: its mesh is a combined one.
                if (meshFilter == null || meshFilter.sharedMesh == null ||
                    (meshFilter.TryGetComponent<UnityEngine.Renderer>(out var renderer) && renderer.isPartOfStaticBatch))
                    continue;

                var registry = SceneGuidRegistry.GetOrCreate(meshFilter.gameObject.scene);
                if (!registry.TryGetComponent<StaticBatchedMeshes>(out var originalMeshes))
                    originalMeshes = registry.gameObject.AddComponent<StaticBatchedMeshes>();

                originalMeshes.Add(meshFilter, meshFilter.sharedMesh);
            }
        }

        private void Add(UnityEngine.MeshFilter meshFilter, Mesh mesh)
        {
            meshFilters.Add(meshFilter);
            meshes.Add(mesh);
            if (_originalMeshes != null)
                _originalMeshes[meshFilter] = mesh;
        }

        private bool TryGet(UnityEngine.MeshFilter meshFilter, out Mesh mesh)
        {
            if (_originalMeshes == null)
            {
                _originalMeshes = new Dictionary<UnityEngine.MeshFilter, Mesh>(meshFilters.Count);
                for (var i = 0; i < meshFilters.Count; i++)
                {
                    if (meshFilters[i] != null)
                        _originalMeshes[meshFilters[i]] = meshes[i];
                }
            }

            return _originalMeshes.TryGetValue(meshFilter, out mesh) && mesh != null;
        }
    }
}
