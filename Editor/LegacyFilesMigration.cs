using System;
using System.IO;
using System.Linq;
using PLUME.Core;
using PLUME.Core.Settings;
using UnityEditor;
using UnityRuntimeGuid;

namespace PLUME.Editor
{
    /// <summary>
    /// Moves the files earlier versions created in Assets/Resources into PLUME's folder, Assets/PLUME, keeping their
    /// GUIDs, then removes the folders left empty. Also renames PLUME's folder when spelled with another casing.
    /// </summary>
    internal static class LegacyFilesMigration
    {
        private const string LegacySettingsFolder = "Assets/Resources/" + FileSettingsProvider.LegacyBasePath;

        [InitializeOnLoadMethod]
        private static void ScheduleMigration()
        {
            AssetsGuidRegistry.RegistryFolder = PlumeAssetFolders.Resources;
            EditorApplication.delayCall += Migrate;
        }

        private static void Migrate()
        {
            // Moving assets while Unity imports or compiles fails.
            if (EditorApplication.isUpdating || EditorApplication.isCompiling)
            {
                EditorApplication.delayCall += Migrate;
                return;
            }

            RenameToCasingOf(PlumeAssetFolders.Root);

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

        /// <summary>
        /// Renames the folder spelled with another casing (Assets/Plume for Assets/PLUME), keeping the GUIDs of its
        /// assets: the asset database finds a path whatever its casing but returns the folder's, failing comparisons.
        /// </summary>
        internal static void RenameToCasingOf(string folder)
        {
            var parent = Path.GetDirectoryName(folder)!.Replace('\\', '/');
            var subFolders = AssetDatabase.GetSubFolders(parent);
            var existing =
                subFolders.FirstOrDefault(path => string.Equals(path, folder, StringComparison.OrdinalIgnoreCase));
            if (existing == null || subFolders.Contains(folder))
                return;

            // Through another name: case-insensitive file systems (Windows, macOS) take a case-only move for a no-op.
            var temporary = AssetDatabase.GenerateUniqueAssetPath(folder + "_Renaming");
            var error = AssetDatabase.MoveAsset(existing, temporary);
            if (string.IsNullOrEmpty(error))
                error = AssetDatabase.MoveAsset(temporary, folder);

            if (string.IsNullOrEmpty(error))
                Logger.Log($"Renamed {existing} to {folder}, the name of PLUME's folder.");
            else
                Logger.LogError($"Failed to rename {existing} to {folder}, the name of PLUME's folder: {error}");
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
