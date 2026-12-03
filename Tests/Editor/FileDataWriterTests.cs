using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using K4os.Compression.LZ4.Streams;
using NUnit.Framework;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Core.Recorder.Writer;
using PLUME.Sample;
using PLUME.Sample.Common;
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
        public void Keyframes_StartLZ4FramesDecodableFromTheirOffsets_WithTheTimelessSamplesButNotTheDeclarations()
        {
            using var record = new Record(new Clock(), new RecordMetadata(_name, "", DateTime.UtcNow),
                Allocator.Persistent);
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

            Assert.AreEqual("xhabhcd", Decode(path, 0));
            Assert.AreEqual("hcd", Decode(path, (long)metrics.Keyframes[1].Offset));
        }

        [Test]
        public void Keyframes_WaitUntilTheyTakeAtMostTheirShareOfTheSegment()
        {
            using var record = new Record(new Clock(), new RecordMetadata(_name, "", DateTime.UtcNow),
                Allocator.Persistent);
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
                using var first = new Record(new Clock(), new RecordMetadata(_name + "-first", "", DateTime.UtcNow),
                    Allocator.Persistent);
                using var second = new Record(new Clock(), new RecordMetadata(_name + "-second", "", DateTime.UtcNow),
                    Allocator.Persistent);
                var dispatcher = new DataDispatcher();

                dispatcher.Start(first);
                var stop = dispatcher.StopAsync();
                dispatcher.Stop();
                dispatcher.Start(second);
                resumption.Resume();
                Assert.That(stop.IsCompleted);

                second.RecordTimelessManagedSample(new Marker { Label = "after the restart" });
                dispatcher.Stop();

                var path = Directory.GetFiles(Application.persistentDataPath, $"{_name}-second*.plm").Single();
                Assert.That(Decode(path, 0), Does.Contain("after the restart"));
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
