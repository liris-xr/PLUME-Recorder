using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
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

        // liblsl only sends an inlet the samples pushed once its stream is open.
        [Test]
        public void CreatedInlet_ReceivesTheSamplesPushedBeforeItsFirstPull()
        {
            var name = $"plume-test-{Guid.NewGuid():N}";
            using var outlet =
                new StreamOutlet(new StreamInfo(name, "Test", 1, 100, channel_format_t.cf_float32, name));
            var resolved = Lsl.resolve_stream("name", name, 1, 5);
            Assume.That(resolved, Is.Not.Empty, "The LSL stream was not resolved.");

            var inlet = LslRecorderModule.CreateBufferedInlet(channel_format_t.cf_float32, resolved[0], 1);
            try
            {
                // Long enough to connect, then to receive the samples.
                Thread.Sleep(500);
                for (var i = 0; i < 10; i++)
                    outlet.push_sample(new[] { (float)i });
                Thread.Sleep(200);

                Assert.That(inlet.PullChunk(), Is.EqualTo(10));
            }
            finally
            {
                inlet.Close();
            }
        }

        // pull_chunk waits for the stream's full info without timeout: pulling a stream gone before sending it would
        // block the recorder thread forever.
        [Test]
        public void StreamGoneBeforeSendingItsInfo_IsNotReadyToPull()
        {
            var name = $"plume-test-{Guid.NewGuid():N}";
            var outlet = new StreamOutlet(new StreamInfo(name, "Test", 1, 100, channel_format_t.cf_float32, name));
            var resolved = Lsl.resolve_stream("name", name, 1, 5);
            Assume.That(resolved, Is.Not.Empty, "The LSL stream was not resolved.");

            var inlet = LslRecorderModule.CreateBufferedInlet(channel_format_t.cf_float32, resolved[0], 1);
            outlet.Dispose();
            try
            {
                Assert.IsFalse(inlet.IsReadyToPull(true));
            }
            finally
            {
                inlet.Close();
            }
        }

        // liblsl takes about half a second to measure the first clock offset of a stream: the other streams must not
        // wait for it to be opened and pulled.
        [Test]
        public void StreamsResolvedTogether_AreRecordedFromTheSameTime()
        {
            var markers = new[] { 4242.5f, 4243.5f, 4244.5f };
            var outlets = markers.Select(_ => $"plume-test-{Guid.NewGuid():N}")
                .Select(name =>
                    new StreamOutlet(new StreamInfo(name, "Test", 1, 100, channel_format_t.cf_float32, name)))
                .ToArray();

            var module = new LslRecorderModule();
            var ctx = new RecorderContext(new List<IRecorderModule> { module }.AsReadOnly(), new SafeRefProvider(),
                new FileSettingsProvider());
            using var record = new Record(new Clock(), new RecordMetadata("lsl", "", DateTime.UtcNow),
                Allocator.Persistent);
            ctx.CurrentRecord = record;
            ((IRecorderModule)module).Create(ctx);
            try
            {
                ctx.Status = RecorderStatus.Recording;
                ((IRecorderModule)module).StartRecording(ctx);
                var stopwatch = Stopwatch.StartNew();
                while (stopwatch.Elapsed.TotalSeconds < 2)
                {
                    for (var i = 0; i < outlets.Length; i++)
                        outlets[i].push_sample(new[] { markers[i] });
                    Thread.Sleep(10);
                }
            }
            finally
            {
                ctx.Status = RecorderStatus.Stopped;
                ((IRecorderModule)module).StopRecording(ctx);
                ((IRecorderModule)module).Destroy(ctx);
                foreach (var outlet in outlets)
                    outlet.Dispose();
            }

            var firstSampleTimes = Recorded(record)
                .Where(s => s.Payload.Is(StreamSample.Descriptor))
                .Select(s => (s.Timestamp, s.Payload.Unpack<StreamSample>().FloatValues))
                .Where(s => s.FloatValues != null && markers.Contains(s.FloatValues.Value[0]))
                .GroupBy(s => s.FloatValues.Value[0], s => s.Timestamp / 1e9)
                .Select(times => times.Min()).ToList();

            TestContext.WriteLine($"First samples at {string.Join(", ", firstSampleTimes)} s");
            Assert.That(firstSampleTimes, Has.Count.EqualTo(markers.Length));
            // About 0.7 s apart when the streams waited for each other. Streams found at the next resolution start a
            // resolve interval (100 ms by default) later.
            Assert.That(firstSampleTimes.Max() - firstSampleTimes.Min(), Is.LessThan(0.3));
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
