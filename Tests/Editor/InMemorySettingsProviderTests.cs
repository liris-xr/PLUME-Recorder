using NUnit.Framework;
using PLUME.Core.Settings;
using UnityEditor;
using UnityEngine;

namespace Tests.Editor
{
    [TestFixture]
    public class InMemorySettingsProviderTests
    {
        [Test]
        public void GetOrCreate_WithoutOverride_GivesTheDefaultsRatherThanTheProjectAsset()
        {
            var provider = new InMemorySettingsProvider();

            var settings = provider.GetOrCreate<FrameRecorderModuleSettings>();

            Assert.That(AssetDatabase.Contains(settings), Is.False);
            Assert.That(JsonUtility.ToJson(settings),
                Is.EqualTo(JsonUtility.ToJson(ScriptableObject.CreateInstance<FrameRecorderModuleSettings>())));
            Assert.That(provider.GetOrCreate<FrameRecorderModuleSettings>(), Is.SameAs(settings));
        }

        [Test]
        public void GetOrCreate_WithOverride_GivesTheOverride()
        {
            var overridden = ScriptableObject.CreateInstance<FrameRecorderModuleSettings>();
            overridden.keyframeInterval = 0;
            var provider = new InMemorySettingsProvider(overridden);

            Assert.That(provider.GetOrCreate<FrameRecorderModuleSettings>(), Is.SameAs(overridden));
        }
    }
}
