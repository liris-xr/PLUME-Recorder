using System.Collections.Generic;
using PLUME.Base.Module.Unity.MeshFilter;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PLUME.Editor
{
    /// <summary>
    /// Saves the meshes that static batching is about to combine, in each scene being built or entering play mode, so
    /// that the original meshes are recorded. Runs before Unity's static batching, itself a scene processor of order
    /// 0. Only the processed scene is changed, never the scene file.
    /// </summary>
    internal class StaticBatchingSceneProcessor : IProcessSceneWithReport
    {
        public int callbackOrder => -1;

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            var meshFilters = new List<MeshFilter>();
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var meshFilter in root.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (GameObjectUtility.AreStaticEditorFlagsSet(meshFilter.gameObject,
                            StaticEditorFlags.BatchingStatic))
                        meshFilters.Add(meshFilter);
                }
            }

            StaticBatchedMeshes.Capture(meshFilters);
        }
    }
}
