using UnityEngine;
using UnityRuntimeGuid;

namespace PLUME.Core.Object
{
    /// <summary>
    /// The game object holding PLUME's data in each scene (its GUID registry, and the original meshes of static
    /// batches), named after PLUME so that users recognize it. Scenes created before keep their former object.
    /// </summary>
    internal static class PlumeSceneObject
    {
        private const string Name = "PLUME";

#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void NameSceneGuidRegistries() => SceneGuidRegistry.GameObjectName = Name;
    }
}
