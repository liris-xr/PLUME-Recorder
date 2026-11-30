using System;
using System.Collections.Generic;
using PLUME.Core.Hooks;
using UnityEngine;
using UnityEngine.Scripting;
using Object = UnityEngine.Object;

namespace PLUME.Base.Hooks
{
    /// <summary>
    /// Runtime static batching, which replaces the meshes of the combined mesh filters natively, without any hooked
    /// setter.
    /// </summary>
    [Preserve]
    public class StaticBatchingHooks : IRegisterHooksCallback
    {
        public delegate void OnCombiningDelegate(IReadOnlyList<MeshFilter> meshFilters);

        // Raised before the meshes are combined, with the mesh filters that can be.
        public static event OnCombiningDelegate OnCombining = delegate { };

        public void RegisterHooks(HooksRegistry hooksRegistry)
        {
            hooksRegistry.RegisterOverloadHooks(typeof(StaticBatchingHooks), nameof(CombineAndNotify),
                typeof(StaticBatchingUtility), nameof(StaticBatchingUtility.Combine));
        }

        private static void NotifyCombining(IReadOnlyList<MeshFilter> meshFilters)
        {
            try
            {
                OnCombining(meshFilters);
            }
            catch (Exception e)
            {
                HookErrors.Report($"{nameof(StaticBatchingHooks)}.{nameof(OnCombining)}",
                    "Failed to save the meshes about to be combined: they will be replayed without geometry. The " +
                    "application is not affected.", e);
            }
        }

        // Without root, Unity combines every mesh filter of the loaded scenes.
        public static void CombineAndNotify(GameObject staticBatchRoot)
        {
            NotifyCombining(staticBatchRoot == null
                ? Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None)
                : staticBatchRoot.GetComponentsInChildren<MeshFilter>());
            StaticBatchingUtility.Combine(staticBatchRoot);
        }

        public static void CombineAndNotify(GameObject[] gos, GameObject staticBatchRoot)
        {
            var meshFilters = new List<MeshFilter>();
            foreach (var go in gos ?? Array.Empty<GameObject>())
            {
                if (go != null && go.TryGetComponent<MeshFilter>(out var meshFilter))
                    meshFilters.Add(meshFilter);
            }

            NotifyCombining(meshFilters);
            StaticBatchingUtility.Combine(gos, staticBatchRoot);
        }
    }
}
