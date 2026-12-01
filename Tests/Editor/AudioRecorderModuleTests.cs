using NUnit.Framework;
using PLUME.Base.Module.Unity.Audio;

namespace Tests.Editor
{
    [TestFixture]
    public class AudioRecorderModuleTests
    {
        [Test]
        public void AlignChunk_AfterAGap_PadsWholeFrames()
        {
            var aligned = AudioRecorderModule.AlignChunk(new[] { 1f, 2f }, 2, 2, 3, 0);

            Assert.That(aligned, Is.EqualTo(new[] { 0f, 0f, 0f, 0f, 0f, 0f, 1f, 2f }));
        }

        [Test]
        public void AlignChunk_OverlappingTheFile_TrimsTheOverlap()
        {
            var aligned = AudioRecorderModule.AlignChunk(new[] { 1f, 2f, 3f, 4f, 5f, 6f }, 2, 2, -2, 0);

            Assert.That(aligned, Is.EqualTo(new[] { 5f, 6f }));
        }

        [Test]
        public void AlignChunk_WithinTheThreshold_WritesTheChunkAsIs()
        {
            var aligned = AudioRecorderModule.AlignChunk(new[] { 1f, 2f }, 2, 2, -1, 1);

            Assert.That(aligned, Is.EqualTo(new[] { 1f, 2f }));
        }

        [Test]
        public void AlignChunk_MonoToStereo_DuplicatesTheChannel()
        {
            var aligned = AudioRecorderModule.AlignChunk(new[] { 1f, 2f }, 1, 2, 0, 0);

            Assert.That(aligned, Is.EqualTo(new[] { 1f, 1f, 2f, 2f }));
        }

        [Test]
        public void AlignChunk_StereoToMono_AveragesTheChannels()
        {
            var aligned = AudioRecorderModule.AlignChunk(new[] { 1f, 3f, 2f, 4f }, 2, 1, 0, 0);

            Assert.That(aligned, Is.EqualTo(new[] { 2f, 3f }));
        }
    }
}
