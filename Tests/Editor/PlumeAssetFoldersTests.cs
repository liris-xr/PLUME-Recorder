using System.IO;
using System.Reflection;
using NUnit.Framework;
using PLUME.Core;
using PLUME.Core.Settings;
using PLUME.Editor;
using UnityEditor;
using UnityEngine;
using UnityRuntimeGuid;

namespace Tests.Editor
{
    public class PlumeAssetFoldersTests
    {
        private const string Folder = "Assets/PLUME_CasingTest";
        private const string OtherCasing = "Assets/plume_casingtest";

        [TearDown]
        public void TearDown()
        {
            AssetDatabase.DeleteAsset(Folder);
            AssetDatabase.DeleteAsset(OtherCasing);
        }

        [Test]
        public void FolderSpelledWithAnotherCasing_IsRenamedKeepingItsAssets()
        {
            AssetDatabase.CreateFolder("Assets", Path.GetFileName(OtherCasing));
            AssetDatabase.CreateAsset(new AnimationClip(), OtherCasing + "/Clip.anim");
            var folderGuid = AssetDatabase.AssetPathToGUID(OtherCasing);
            var clipGuid = AssetDatabase.AssetPathToGUID(OtherCasing + "/Clip.anim");

            LegacyFilesMigration.RenameToCasingOf(Folder);

            CollectionAssert.Contains(AssetDatabase.GetSubFolders("Assets"), Folder);
            CollectionAssert.DoesNotContain(AssetDatabase.GetSubFolders("Assets"), OtherCasing);
            Assert.AreEqual(Folder, AssetDatabase.GUIDToAssetPath(folderGuid));
            Assert.AreEqual(Folder + "/Clip.anim", AssetDatabase.GUIDToAssetPath(clipGuid));
            // On disk too: a case-insensitive file system keeps the old casing through a case-only rename.
            Assert.AreEqual(Path.GetFileName(Folder),
                Path.GetFileName(Directory.GetDirectories("Assets", Path.GetFileName(Folder))[0]));
        }

        [Test]
        public void PlumeAssets_AreAllUnderTheSameFolder()
        {
            // Private to the IL post-processor, which the tests cannot reference.
            var hooksSettingsPath = (string)System.Type
                .GetType("PLUME.Editor.CodeGen.HooksILPostProcessor, Unity.PLUME.Recorder.CodeGen")?
                .GetField("HooksSettingsAssetPath", BindingFlags.NonPublic | BindingFlags.Static)?
                .GetRawConstantValue();

            StringAssert.StartsWith(PlumeAssetFolders.Root + "/", FileSettingsProvider.Folder);
            StringAssert.StartsWith(PlumeAssetFolders.Root + "/", AssetsGuidRegistry.RegistryFolder);
            StringAssert.StartsWith(PlumeAssetFolders.Root + "/", hooksSettingsPath);
#if PARTICLE_SYSTEM_ENABLED
            StringAssert.StartsWith(PlumeAssetFolders.Root + "/", ParticleSystemSettingsExporter.Folder);
#endif
        }
    }
}
