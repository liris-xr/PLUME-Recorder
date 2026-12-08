using System.Linq;
using NUnit.Framework;
using PLUME.Editor.Core.Settings;

namespace Tests.Editor
{
    [TestFixture]
    public class SettingsProvidersTests
    {
        // Users' Project Settings pages and searches rely on these paths.
        [Test]
        public void CreateSettingsProviders_GivesOnePagePerSettingsType_AtItsPath()
        {
            var providers = SettingsProviders.CreateSettingsProviders();

            Assert.That(providers.Select(provider => provider.settingsPath), Is.EquivalentTo(new[]
            {
                "Project/PLUME Recorder",
                "Project/PLUME Recorder/Hooks",
                "Project/PLUME Recorder/Audio Recorder",
                "Project/PLUME Recorder/LabStreamingLayer",
                "Project/PLUME Recorder/Frame Recorder",
                "Project/PLUME Recorder/Frame Recorder/Transform",
                "Project/PLUME Recorder/Frame Recorder/Skinned Mesh Renderer Blend Shape"
            }));
        }
    }
}
