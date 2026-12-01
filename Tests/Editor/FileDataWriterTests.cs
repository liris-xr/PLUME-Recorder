using System;
using System.IO;
using System.Linq;
using System.Text;
using K4os.Compression.LZ4.Streams;
using NUnit.Framework;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Core.Recorder.Writer;
using PLUME.Sample;
using Unity.Collections;
using UnityEngine;
using RecordMetadata = PLUME.Core.Recorder.RecordMetadata;

namespace Tests.Editor
{
    [TestFixture]
    public class FileDataWriterTests
    {
        private string _name;

        [SetUp]
        public void SetUp() => _name = $"writer-test-{Guid.NewGuid():N}";

        [TearDown]
        public void TearDown()
        {
            foreach (var file in Directory.GetFiles(Application.persistentDataPath, $"{_name}*"))
                File.Delete(file);
        }

        [Test]
        public void Keyframes_StartLZ4FramesDecodableFromTheirOffsets_WithTheTimelessSamples()
        {
            using var record = new Record(new Clock(), new RecordMetadata(_name, "", DateTime.UtcNow),
                Allocator.Persistent);
            var writer = new FileDataWriter(record);

            using (var timeless = new DataChunks(Allocator.Persistent))
            {
                timeless.Add(Encoding.ASCII.GetBytes("h"));
                writer.WriteTimelessData(timeless);
            }

            record.AddKeyframe(new FrameInfo(0, 1, true));
            Write(writer, (0, "a"));
            record.AddKeyframe(new FrameInfo(100, 2, true));
            Write(writer, (50, "b"), (100, "c"), (150, "d"));
            writer.Close();

            var path = Directory.GetFiles(Application.persistentDataPath, $"{_name}*.plm").Single();
            RecordMetrics metrics;
            using (var meta = File.OpenRead(path + ".meta"))
            {
                PLUME.Sample.RecordMetadata.Parser.ParseDelimitedFrom(meta);
                metrics = RecordMetrics.Parser.ParseDelimitedFrom(meta);
            }

            Assert.That(metrics.Keyframes.Select(k => (k.Timestamp, k.FrameNumber)),
                Is.EqualTo(new[] { (0UL, 1), (100UL, 2) }));
            Assert.AreEqual(0, metrics.Keyframes[0].Offset);

            Assert.AreEqual("habhcd", Decode(path, 0));
            Assert.AreEqual("hcd", Decode(path, (long)metrics.Keyframes[1].Offset));
        }

        // A reader decodes every LZ4 frame from the offset on, a decoder possibly ending with its frame.
        private static string Decode(string path, long offset)
        {
            using var file = File.OpenRead(path);
            file.Position = offset;
            var decoded = new StringBuilder();
            while (file.Position < file.Length)
            {
                using var reader = new StreamReader(LZ4Stream.Decode(file, leaveOpen: true), Encoding.ASCII);
                decoded.Append(reader.ReadToEnd());
            }

            return decoded.ToString();
        }

        private static void Write(FileDataWriter writer, params (ulong Timestamp, string Data)[] chunks)
        {
            using var dataChunks = new DataChunksTimestamped(Allocator.Persistent);
            foreach (var (timestamp, data) in chunks)
                dataChunks.Add(Encoding.ASCII.GetBytes(data), timestamp);
            writer.WriteTimestampedData(dataChunks);
        }
    }
}
