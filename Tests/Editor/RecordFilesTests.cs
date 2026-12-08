using System;
using System.IO;
using NUnit.Framework;
using PLUME.Core.Recorder.Writer;
using RecordMetadata = PLUME.Core.Recorder.RecordMetadata;

namespace Tests.Editor
{
    [TestFixture]
    public class RecordFilesTests
    {
        private string _directory;

        [SetUp]
        public void SetUp() =>
            _directory = Directory.CreateDirectory(Path.Join(Path.GetTempPath(), $"plume-{Guid.NewGuid():N}")).FullName;

        [TearDown]
        public void TearDown() => Directory.Delete(_directory, true);

        [TestCase(".plm")]
        [TestCase(".plm.meta")]
        [TestCase(".wav")]
        public void Files_WithALeftoverFileOfTheirName_AllTakeTheNextName(string leftoverExtension)
        {
            var metadata = new RecordMetadata("my record", "", new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc));
            var baseName = Path.Join(_directory, "my_record_2026-01-02T03-04-05Z");
            File.WriteAllText(baseName + leftoverExtension, "");

            var files = RecordFiles.Create(metadata, _directory);

            Assert.That(files.RecordPath, Is.EqualTo(baseName + "_1.plm"));
            Assert.That(files.MetaPath, Is.EqualTo(baseName + "_1.plm.meta"));
            Assert.That(files.AudioPath, Is.EqualTo(baseName + "_1.wav"));
        }
    }
}
