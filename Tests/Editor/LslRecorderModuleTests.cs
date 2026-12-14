using System;
using System.Collections.Generic;
using System.Diagnostics;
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
            var stream = new FakeLslStream("stream", format, channels, new[] { 10.0, 10.5 }) { ClockOffset = 0.25 };

            var samples = RecordStreams(new LslRecorderModule(new FakeLslStreamSource(stream)),
                () => Wait(() => stream.IsPulled));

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

        // pull_chunk waits for the stream's full info without timeout: pulling a stream gone before sending it would
        // block the recorder thread forever.
        [Test]
        public void Stream_IsPulledOnlyOnceItsFullInfoIsReceived()
        {
            var late = new FakeLslStream("late", channel_format_t.cf_float32, new[] { 1f }, new[] { 10.0 })
                { FullInfoReceived = false };
            var gone = new FakeLslStream("gone", channel_format_t.cf_float32, new[] { 2f }, new[] { 10.0 })
                { FullInfoReceived = false };
            var source = new FakeLslStreamSource(late, gone);

            var samples = RecordStreams(new LslRecorderModule(source), () =>
            {
                Wait(() => source.Resolutions > 2);
                late.FullInfoReceived = true;
                Wait(() => late.IsPulled);
            });

            Assert.IsFalse(late.PulledBeforeFullInfo);
            Assert.IsFalse(gone.PulledBeforeFullInfo);
            Assert.That(StreamValues(samples, "1"), Is.EqualTo(new object[] { 1f }));
            Assert.That(StreamValues(samples, "2"), Is.Empty);
        }

        // The resolver finds the open streams again at each resolution.
        [Test]
        public void StreamResolvedAgain_IsRecordedOnce()
        {
            var stream = new FakeLslStream("stream", channel_format_t.cf_float32, new[] { 1f, 2f },
                new[] { 10.0, 10.5 });
            var source = new FakeLslStreamSource(stream);

            var samples = RecordStreams(new LslRecorderModule(source), () => Wait(() => source.Resolutions > 2));

            Assert.That(stream.OpenedInlets, Is.EqualTo(1));
            Assert.That(StreamValues(samples, "1"), Is.EqualTo(new object[] { 1f, 2f }));
        }

        // Readers map the samples of each stream back to its own clock with the offset recorded with its first sample.
        [Test]
        public void ClockOffset_IsRecordedForEachStream_WithItsFirstSample()
        {
            var first = new FakeLslStream("first", channel_format_t.cf_float32, new[] { 1f, 2f },
                new[] { 10.0, 10.5 }) { ClockOffset = 0.25 };
            var second = new FakeLslStream("second", channel_format_t.cf_float32, new[] { 3f }, new[] { 20.0 })
                { ClockOffset = -0.5 };

            var samples = RecordStreams(new LslRecorderModule(new FakeLslStreamSource(first, second)),
                () => Wait(() => first.IsPulled && second.IsPulled));

            var offsets = samples.Where(s => s.Payload.Is(StreamClockOffset.Descriptor))
                .Select(s => (s.Timestamp, s.Payload.Unpack<StreamClockOffset>()))
                .Select(s => (s.Timestamp, s.Item2.StreamId, s.Item2.Offset));
            Assert.That(offsets, Is.EqualTo(new[]
            {
                ((ulong)((10.0 + 0.25) * 1_000_000_000), "1", 0.25),
                ((ulong)((20.0 - 0.5) * 1_000_000_000), "2", -0.5)
            }));
        }

        // liblsl takes about half a second to measure the first clock offset of a stream: the other streams must not
        // wait for it, and its first samples wait in its inlet meanwhile.
        [Test]
        public void StreamWaitingForItsClockOffset_DelaysNeitherTheOthersNorItsFirstSamples()
        {
            var waiting = new FakeLslStream("waiting", channel_format_t.cf_float32, new[] { 1f, 2f },
                new[] { 10.0, 10.5 }) { ClockOffset = double.NaN };
            var other = new FakeLslStream("other", channel_format_t.cf_float32, new[] { 3f }, new[] { 10.0 });

            var samples = RecordStreams(new LslRecorderModule(new FakeLslStreamSource(waiting, other)), () =>
            {
                Wait(() => other.IsPulled);
                Assert.That(waiting.PulledSamples, Is.Zero);
                waiting.ClockOffset = 0;
                Wait(() => waiting.IsPulled);
            });

            Assert.That(StreamValues(samples, "1"), Is.EqualTo(new object[] { 1f, 2f }));
            Assert.That(StreamValues(samples, "2"), Is.EqualTo(new object[] { 3f }));
        }

        // liblsl only sends an inlet the samples pushed once its stream is open.
        [Test]
        public void OpenedInlet_ReceivesTheSamplesPushedBeforeItsFirstPull()
        {
            var name = $"plume-test-{Guid.NewGuid():N}";
            using var outlet =
                new StreamOutlet(new StreamInfo(name, "Test", 1, 100, channel_format_t.cf_float32, name));
            var resolved = Lsl.resolve_stream("name", name, 1, 5);
            Assume.That(resolved, Is.Not.Empty, "The LSL stream was not resolved.");

            var inlet = new LibLslStreamInfo(resolved[0]).OpenInlet();
            try
            {
                // Long enough to connect, then to receive the samples.
                Thread.Sleep(500);
                for (var i = 0; i < 10; i++)
                    outlet.push_sample(new[] { (float)i });
                Thread.Sleep(200);

                Assert.That(inlet.PullChunk(new float[64], new double[64], 1), Is.EqualTo(10));
            }
            finally
            {
                inlet.Close();
            }
        }

        // On liblsl, which takes about half a second to measure the first clock offset of a stream: the other streams
        // must not wait for it to be opened and pulled.
        [Test]
        public void StreamsResolvedTogether_AreRecordedFromTheSameTime()
        {
            var markers = new[] { 4242.5f, 4243.5f, 4244.5f };
            var outlets = markers.Select(_ => $"plume-test-{Guid.NewGuid():N}")
                .Select(name =>
                    new StreamOutlet(new StreamInfo(name, "Test", 1, 100, channel_format_t.cf_float32, name)))
                .ToArray();

            List<PackedSample> samples;
            try
            {
                samples = RecordStreams(new LslRecorderModule(), () =>
                {
                    var stopwatch = Stopwatch.StartNew();
                    while (stopwatch.Elapsed.TotalSeconds < 2)
                    {
                        for (var i = 0; i < outlets.Length; i++)
                            outlets[i].push_sample(new[] { markers[i] });
                        Thread.Sleep(10);
                    }
                });
            }
            finally
            {
                foreach (var outlet in outlets)
                    outlet.Dispose();
            }

            var firstSampleTimes = samples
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

        // Records with the module until whileRecording returns, then takes the timestamped samples.
        private static List<PackedSample> RecordStreams(LslRecorderModule module, Action whileRecording)
        {
            var ctx = new RecorderContext(new List<IRecorderModule> { module }.AsReadOnly(), new SafeRefProvider(),
                new InMemorySettingsProvider());
            using var record = new Record(new Clock(), new RecordMetadata("lsl", "", DateTime.UtcNow),
                Allocator.Persistent);
            ctx.CurrentRecord = record;
            ((IRecorderModule)module).Create(ctx);
            try
            {
                ctx.Status = RecorderStatus.Recording;
                ((IRecorderModule)module).StartRecording(ctx);
                whileRecording();
            }
            finally
            {
                ctx.Status = RecorderStatus.Stopped;
                ((IRecorderModule)module).StopRecording(ctx);
                ((IRecorderModule)module).Destroy(ctx);
            }

            return record.TakeTimestampedSamples();
        }

        private static void Wait(Func<bool> condition) =>
            Assert.IsTrue(SpinWait.SpinUntil(condition, TimeSpan.FromSeconds(5)), "Timed out.");

        private static IEnumerable<object> StreamValues(IEnumerable<PackedSample> samples, string streamId) =>
            samples.Where(s => s.Payload.Is(StreamSample.Descriptor)).Select(s => s.Payload.Unpack<StreamSample>())
                .Where(s => s.StreamId == streamId).SelectMany(Values);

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
