using System.IO;
using PLUME.Core.Settings;
using UnityEditor;
using UnityRuntimeGuid;

namespace PLUME.Editor
{
    /// <summary>
    /// Moves the files earlier versions created in Assets/Resources into PLUME's folder, Assets/PLUME, keeping their
    /// GUIDs, then removes the folders left empty.
    /// </summary>
    internal static class LegacyFilesMigration
    {
        private const string LegacySettingsFolder = "Assets/Resources/" + FileSettingsProvider.LegacyBasePath;

        [InitializeOnLoadMethod]
        private static void ScheduleMigration() => EditorApplication.delayCall += Migrate;

        private static void Migrate()
        {
            // Moving assets while Unity imports or compiles fails.
            if (EditorApplication.isUpdating || EditorApplication.isCompiling)
            {
                EditorApplication.delayCall += Migrate;
                return;
            }

            // Moves the registry if it is in its legacy place.
            AssetsGuidRegistry.GetOrCreate();

            if (AssetDatabase.IsValidFolder(LegacySettingsFolder))
            {
                AssetsGuidRegistry.CreateFolders(FileSettingsProvider.Folder);
                foreach (var guid in AssetDatabase.FindAssets("", new[] { LegacySettingsFolder }))
                {
                    var path = AssetDatabase.GUIDToAssetPath(guid);
                    AssetDatabase.MoveAsset(path, FileSettingsProvider.Folder + "/" + Path.GetFileName(path));
                }
            }

            DeleteIfEmpty(LegacySettingsFolder);
            DeleteIfEmpty("Assets/Resources/Settings");
            DeleteIfEmpty("Assets/Resources");
        }

        // Only folders PLUME created may be empty: Assets/Resources is the user's as well.
        private static void DeleteIfEmpty(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder) && AssetDatabase.FindAssets("", new[] { folder }).Length == 0 &&
                AssetDatabase.GetSubFolders(folder).Length == 0)
                AssetDatabase.DeleteAsset(folder);
        }
    }
}
