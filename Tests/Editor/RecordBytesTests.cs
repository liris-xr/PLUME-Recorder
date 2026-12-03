using System;
using System.Linq;
using System.Security.Cryptography;
using Google.Protobuf;
using NUnit.Framework;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Sample.Common;
using PLUME.Sample.ProtoBurst.Unity;
using ProtoBurst.Packages.ProtoBurst.Runtime;
using Unity.Collections;
using RecordMetadata = PLUME.Core.Recorder.RecordMetadata;

namespace Tests.Editor
{
    /// <summary>
    /// The bytes the recorder writes for each way of recording a sample, pinned: optimizing how they are produced must
    /// not change them.
    /// </summary>
    [TestFixture]
    public class RecordBytesTests
    {
        // SHA-256 of the bytes written before the frame serialization was rewritten to copy them once.
        private const string ExpectedHash = "fd1bdc4a4db034af51134ba922bdf0e6b1e4080853e29edef83edf632ccd1c66";

        [Test]
        public void RecordedSamples_KeepTheirBytes()
        {
            using var record = new Record(new Clock(), new RecordMetadata("bytes", "", DateTime.UnixEpoch),
                Allocator.Persistent);

            record.RecordTimelessManagedSample(new Marker { Label = "timeless" });
            record.RecordDeclaration(new Marker { Label = "declaration" });
            record.RecordTimelessSample(new TransformCreate(new ComponentId(7)));
            record.RecordTimestampedManagedSample(new Marker { Label = "managed" }, 5);
            using (var typeUrl = SampleTypeUrl.Alloc(Marker.Descriptor, Allocator.Persistent))
                record.RecordTimestampedSample(new Marker { Label = "span" }.ToByteArray().AsSpan(), typeUrl, 300);
            record.RecordTimestampedSample(new TransformCreate(new ComponentId(9)), 300);
            record.RecordTimestampedSample(new TransformCreate(new ComponentId(1)), 2);

            using var writer = new FrameDataWriter(Allocator.Persistent);
            using var frameTypeUrl = SampleTypeUrl.Alloc(PLUME.Sample.ProtoBurst.Unity.Frame.TypeUrl,
                Allocator.Persistent);
            var buffer = new NativeList<byte>(Allocator.Persistent);
            try
            {
                WriteEverySection(writer);
                FrameRecorderModule.RecordFrame(record, new FrameInfo(1_000_000, 70_000), writer, frameTypeUrl,
                    ref buffer);
                writer.Clear();
                WriteEverySection(writer);
                FrameRecorderModule.RecordFrame(record, new FrameInfo(1_000_001, 70_000, true, true), writer,
                    frameTypeUrl, ref buffer);
                writer.Clear();
                FrameRecorderModule.RecordFrame(record, new FrameInfo(1_000_002, 70_001, true), writer, frameTypeUrl,
                    ref buffer);
            }
            finally
            {
                buffer.Dispose();
            }

            var bytes = Bytes(record);
            using var sha256 = SHA256.Create();
            var hash = BitConverter.ToString(sha256.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
            Assert.That(hash, Is.EqualTo(ExpectedHash), Convert.ToBase64String(bytes));
        }

        // Through every way modules write their samples, with a length prefix over a byte and several batches.
        private static void WriteEverySection(FrameDataWriter writer)
        {
            writer.Destroys.WriteManagedBatch(new[] { new Marker { Label = "a" }, new Marker { Label = "bb" } });
            writer.Creates.WriteManaged(new Marker { Label = new string('c', 200) });
            writer.Creates.Write(new TransformCreate(new ComponentId(3)));

            using var creates = new NativeArray<TransformCreate>(
                Enumerable.Range(0, 300).Select(id => new TransformCreate(new ComponentId((uint)id * 1000))).ToArray(),
                Allocator.Persistent);
            writer.Updates.WriteBatch(creates, new FrameDataBatchSerializer<TransformCreate>(
                new FrameDataBatchPrepareSerializeJob<TransformCreate>(),
                new FrameDataBatchSerializeJob<TransformCreate>()));

            var raw = new NativeList<byte>(Allocator.Persistent);
            raw.Add(1);
            raw.Add(2);
            writer.Events.WriteRaw(raw);
            raw.Dispose();
        }

        // Declarations, timeless then timestamped samples, as the dispatcher writes them, with the timestamps.
        private static byte[] Bytes(Record record)
        {
            using var declarations = new DataChunks(Allocator.Persistent);
            using var timeless = new DataChunks(Allocator.Persistent);
            using var timestamped = new DataChunksTimestamped(Allocator.Persistent);
            record.RemoveSamplesToWrite(declarations, timeless, timestamped, null);

            return declarations.GetDataSpan().ToArray()
                .Concat(timeless.GetDataSpan().ToArray())
                .Concat(timestamped.GetDataSpan(0, timestamped.ChunksCount).ToArray())
                .Concat(timestamped.Timestamps.AsArray().SelectMany(BitConverter.GetBytes))
                .ToArray();
        }
    }
}
