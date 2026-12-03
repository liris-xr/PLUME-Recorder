using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using PLUME.Base.Module.LSL;
using PLUME.Core.Object.SafeRef;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module;
using PLUME.Core.Settings;
using PLUME.Sample;
using PLUME.Sample.LSL;
using Unity.Collections;
using RecordMetadata = PLUME.Core.Recorder.RecordMetadata;

namespace Tests.Editor
{
    [TestFixture]
    public class LslRecorderModuleTests
    {
        private static IEnumerable<TestCaseData> Chunks()
        {
            yield return new TestCaseData(channel_format_t.cf_float32, new[] { 1.5f, -2f, 3f, 4.25f },
                new object[] { 1.5f, -2f, 3f, 4.25f });
            yield return new TestCaseData(channel_format_t.cf_double64, new[] { 1.5, -2, 3, 4.25 },
                new object[] { 1.5, -2.0, 3.0, 4.25 });
            yield return new TestCaseData(channel_format_t.cf_string, new[] { "a", "b", "", "d" },
                new object[] { "a", "b", "", "d" });
            yield return new TestCaseData(channel_format_t.cf_int8, new sbyte[] { 1, -2, 3, -4 },
                new object[] { 1, -2, 3, -4 });
            yield return new TestCaseData(channel_format_t.cf_int16, new short[] { 1, -2, 300, -4 },
                new object[] { 1, -2, 300, -4 });
            yield return new TestCaseData(channel_format_t.cf_int32, new[] { 1, -2, 70000, -4 },
                new object[] { 1, -2, 70000, -4 });
            yield return new TestCaseData(channel_format_t.cf_int64, new long[] { 1, -2, 1L << 40, -4 },
                new object[] { 1L, -2L, 1L << 40, -4L });
        }

        // Each sample of a pulled chunk holds its channels, timestamped on the recorder's clock, after the clock offset
        // that maps it there.
        [TestCaseSource(nameof(Chunks))]
        public void PulledChunk_IsRecordedWithItsChannels_AfterItsClockOffset(channel_format_t format, Array channels,
            object[] expected)
        {
            var name = $"plume-test-{Guid.NewGuid():N}";
            using var outlet = new StreamOutlet(new StreamInfo(name, "Test", 2, 100, format, name));
            var resolved = Lsl.resolve_stream("name", name, 1, 5);
            Assume.That(resolved, Is.Not.Empty, "The LSL stream was not resolved.");

            var module = new LslRecorderModule();
            var ctx = new RecorderContext(new List<IRecorderModule> { module }.AsReadOnly(), new SafeRefProvider(),
                new FileSettingsProvider());
            using var record = new Record(new Clock(), new RecordMetadata(name, "", DateTime.UtcNow),
                Allocator.Persistent);
            ctx.CurrentRecord = record;
            ((IRecorderModule)module).Create(ctx);
            var inlet = LslRecorderModule.CreateBufferedInlet(format, resolved[0], 1);
            try
            {
                module.RecordStreamSampleChunk(inlet, 2, channels, new[] { 10.0, 10.5 }, ctx);
            }
            finally
            {
                inlet.Close();
                ((IRecorderModule)module).Destroy(ctx);
            }

            var samples = Recorded(record);
            var offset = samples[0].Payload.Unpack<StreamClockOffset>();
            Assert.That(offset.StreamId, Is.EqualTo("1"));

            var streamSamples = samples.Skip(1).Select(s => (s.Timestamp, s.Payload.Unpack<StreamSample>())).ToList();
            Assert.That(samples.Select(s => s.Timestamp), Is.EqualTo(new[]
            {
                (ulong)((10.0 + offset.Offset) * 1_000_000_000), (ulong)((10.0 + offset.Offset) * 1_000_000_000),
                (ulong)((10.5 + offset.Offset) * 1_000_000_000)
            }));
            Assert.That(streamSamples.Select(s => s.Item2.StreamId), Is.All.EqualTo("1"));
            Assert.That(streamSamples.SelectMany(s => Values(s.Item2)), Is.EqualTo(expected));
        }

        private static List<PackedSample> Recorded(Record record)
        {
            using var declarations = new DataChunks(Allocator.Temp);
            using var timeless = new DataChunks(Allocator.Temp);
            using var timestamped = new DataChunksTimestamped(Allocator.Temp);
            record.RemoveSamplesToWrite(declarations, timeless, timestamped, null);

            using var stream = new MemoryStream(timestamped.GetDataSpan(0, timestamped.ChunksCount).ToArray());
            var samples = new List<PackedSample>();
            while (stream.Position < stream.Length)
                samples.Add(PackedSample.Parser.ParseDelimitedFrom(stream));
            return samples;
        }

        private static IEnumerable<object> Values(StreamSample sample) => sample.ValuesCase switch
        {
            StreamSample.ValuesOneofCase.FloatValues => sample.FloatValues.Value.Cast<object>(),
            StreamSample.ValuesOneofCase.DoubleValues => sample.DoubleValues.Value.Cast<object>(),
            StreamSample.ValuesOneofCase.StringValues => sample.StringValues.Value.Cast<object>(),
            StreamSample.ValuesOneofCase.Int8Values => sample.Int8Values.Value.Cast<object>(),
            StreamSample.ValuesOneofCase.Int16Values => sample.Int16Values.Value.Cast<object>(),
            StreamSample.ValuesOneofCase.Int32Values => sample.Int32Values.Value.Cast<object>(),
            StreamSample.ValuesOneofCase.Int64Values => sample.Int64Values.Value.Cast<object>(),
            _ => Enumerable.Empty<object>()
        };
    }
}
