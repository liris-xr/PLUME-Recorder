using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using NUnit.Framework;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Core.Recorder.Writer;
using PLUME.Sample;
using PLUME.Sample.Common;
using Unity.Collections;
using RecordMetadata = PLUME.Core.Recorder.RecordMetadata;

namespace Tests.Editor
{
    [TestFixture]
    public class FileDataWriterTests
    {
        private string _directory;

        [SetUp]
        public void SetUp() =>
            _directory = Directory.CreateDirectory(Path.Join(Path.GetTempPath(), $"plume-{Guid.NewGuid():N}")).FullName;

        [TearDown]
        public void TearDown() => Directory.Delete(_directory, true);

        [Test]
        public void WrittenRecord_ReadBack_GivesItsMetaAndItsSamplesFromEachKeyframe()
        {
            using var record = new Record(new Clock(), new RecordMetadata("test", "", DateTime.UtcNow),
                Allocator.Persistent, _directory);
            var writer = new FileDataWriter(record);

            record.RecordDeclaration(new Marker { Label = "declaration" });
            record.RecordTimelessManagedSample(new Marker { Label = "timeless" });
            record.AddKeyframe(new FrameInfo(0, 1, true));
            record.RecordTimestampedManagedSample(new Marker { Label = "a" }, 0);
            WriteRecordedSamples(record, writer);
            record.AddKeyframe(new FrameInfo(100, 2, true));
            record.RecordTimestampedManagedSample(new Marker { Label = "b" }, 100);
            WriteRecordedSamples(record, writer);
            writer.Close();

            var (metadata, metrics) = RecordReader.ReadMeta(record.Files.MetaPath);
            Assert.That(metadata.Name, Is.EqualTo("test"));
            Assert.That(metrics.Duration, Is.EqualTo(100));
            Assert.That(Labels(RecordReader.ReadSamples(record.Files.RecordPath)),
                Is.EqualTo(new[] { "declaration", "timeless", "a", "timeless", "b" }));
            Assert.That(Labels(RecordReader.ReadSamples(record.Files.RecordPath, (long)metrics.Keyframes[1].Offset)),
                Is.EqualTo(new[] { "timeless", "b" }));
        }

        [Test]
        public void Keyframes_StartLZ4FramesDecodableFromTheirOffsets_WithTheTimelessSamplesButNotTheDeclarations()
        {
            using var record = new Record(new Clock(), new RecordMetadata("test", "", DateTime.UtcNow),
                Allocator.Persistent, _directory);
            var writer = new FileDataWriter(record);

            using (var declarations = new DataChunks(Allocator.Persistent))
            {
                declarations.Add(Encoding.ASCII.GetBytes("x"));
                writer.WriteDeclarations(declarations);
            }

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

            var path = record.Files.RecordPath;
            var metrics = RecordReader.ReadMeta(record.Files.MetaPath).Metrics;

            Assert.That(metrics.Keyframes.Select(k => (k.Timestamp, k.FrameNumber)),
                Is.EqualTo(new[] { (0UL, 1), (100UL, 2) }));
            Assert.AreEqual(0, metrics.Keyframes[0].Offset);

            Assert.AreEqual("xhabhcd", Decode(path, 0));
            Assert.AreEqual("hcd", Decode(path, (long)metrics.Keyframes[1].Offset));
        }

        [Test]
        public void Keyframes_WaitUntilTheyTakeAtMostTheirShareOfTheSegment()
        {
            using var record = new Record(new Clock(), new RecordMetadata("test", "", DateTime.UtcNow),
                Allocator.Persistent, _directory);
            var writer = new FileDataWriter(record);
            var random = new System.Random(0);

            // Random bytes do not compress: the sizes in the file are those written.
            void WriteNoise(ulong timestamp, int length)
            {
                var bytes = new byte[length];
                random.NextBytes(bytes);
                using var dataChunks = new DataChunksTimestamped(Allocator.Persistent);
                dataChunks.Add(bytes, timestamp);
                writer.WriteTimestampedData(dataChunks);
            }

            Assert.IsTrue(record.CanStartKeyframe(0.1f));
            record.AddKeyframe(new FrameInfo(0, 1, true));
            WriteNoise(0, 100_000);
            WriteNoise(10, 400_000);
            Assert.IsFalse(record.CanStartKeyframe(0.1f));

            WriteNoise(20, 700_000);
            Assert.IsTrue(record.CanStartKeyframe(0.1f));

            record.AddKeyframe(new FrameInfo(30, 2, true));
            Assert.IsFalse(record.CanStartKeyframe(1), "a keyframe already waits for its segment");
            writer.Close();
        }

        // A force stop and a new recording can happen while a stop waits for the dispatcher thread: resuming, the stop
        // leaves the new record alone.
        [Test]
        public void Dispatcher_StopResumingAfterARestart_KeepsWritingTheNewRecord()
        {
            var context = SynchronizationContext.Current;
            var resumption = new ResumptionContext();
            SynchronizationContext.SetSynchronizationContext(resumption);
            try
            {
                using var first = new Record(new Clock(), new RecordMetadata("first", "", DateTime.UtcNow),
                    Allocator.Persistent, _directory);
                using var second = new Record(new Clock(), new RecordMetadata("second", "", DateTime.UtcNow),
                    Allocator.Persistent, _directory);
                var dispatcher = new DataDispatcher();

                dispatcher.Start(first);
                var stop = dispatcher.StopAsync();
                dispatcher.Stop();
                dispatcher.Start(second);
                resumption.Resume();
                Assert.That(stop.IsCompleted);

                second.RecordTimelessManagedSample(new Marker { Label = "after the restart" });
                dispatcher.Stop();

                Assert.That(Decode(second.Files.RecordPath, 0), Does.Contain("after the restart"));
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(context);
            }
        }

        // Holds the continuation of an await until resumed.
        private class ResumptionContext : SynchronizationContext
        {
            private (SendOrPostCallback Callback, object State)? _continuation;

            public override void Post(SendOrPostCallback d, object state)
            {
                lock (this)
                    _continuation = (d, state);
            }

            public void Resume()
            {
                Assert.That(SpinWait.SpinUntil(() => { lock (this) return _continuation != null; }, 5000));
                var (callback, state) = _continuation.Value;
                callback(state);
            }
        }

        private static string Decode(string path, long offset) => string.Concat(RecordReader.ReadSegments(path, offset)
            .Select(segment => new StreamReader(segment, Encoding.ASCII).ReadToEnd()));

        // As the dispatcher writes them.
        private static void WriteRecordedSamples(Record record, FileDataWriter writer)
        {
            using var declarations = new DataChunks(Allocator.Persistent);
            using var timeless = new DataChunks(Allocator.Persistent);
            using var timestamped = new DataChunksTimestamped(Allocator.Persistent);
            record.RemoveSamplesToWrite(declarations, timeless, timestamped, null);
            writer.WriteDeclarations(declarations);
            writer.WriteTimelessData(timeless);
            writer.WriteTimestampedData(timestamped);
        }

        private static string[] Labels(IEnumerable<PackedSample> samples) =>
            samples.Select(sample => sample.Payload.Unpack<Marker>().Label).ToArray();

        private static void Write(FileDataWriter writer, params (ulong Timestamp, string Data)[] chunks)
        {
            using var dataChunks = new DataChunksTimestamped(Allocator.Persistent);
            foreach (var (timestamp, data) in chunks)
                dataChunks.Add(Encoding.ASCII.GetBytes(data), timestamp);
            writer.WriteTimestampedData(dataChunks);
        }
    }
}
