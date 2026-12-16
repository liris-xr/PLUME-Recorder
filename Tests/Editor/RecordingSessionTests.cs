using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using PLUME.Core.Object.SafeRef;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Core.Settings;
using PLUME.Sample.Common;
using UnityEngine;
using Frame = PLUME.Sample.Unity.Frame;
using RecordMetadata = PLUME.Core.Recorder.RecordMetadata;
using RecordMetadataSample = PLUME.Sample.RecordMetadata;

namespace Tests.Editor
{
    /// <summary>
    /// Records trial after trial as the recorder does, each record in a session of its own, written in memory. The
    /// continuations of a stop run on the test thread, as Unity runs them on the main thread: an abort or a start can
    /// come in between.
    /// </summary>
    [TestFixture]
    public class RecordingSessionTests
    {
        private readonly List<RecordingSession> _sessions = new();
        private SynchronizationContext _previousContext;
        private MainThreadContext _mainThread;
        private CountingModule _module;
        private RecorderContext _ctx;

        [SetUp]
        public void SetUp()
        {
            _previousContext = SynchronizationContext.Current;
            _mainThread = new MainThreadContext();
            SynchronizationContext.SetSynchronizationContext(_mainThread);

            _module = new CountingModule();
            _ctx = new RecorderContext(new List<IRecorderModule> { new FrameRecorderModule(), _module }.AsReadOnly(),
                new SafeRefProvider(), new InMemorySettingsProvider());
            _ctx.CallModules(nameof(IRecorderModule.Create), (module, ctx) => module.Create(ctx));
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var session in _sessions)
                session.Abort();
            _sessions.Clear();
            _ctx.CallModules(nameof(IRecorderModule.Destroy), (module, ctx) => module.Destroy(ctx),
                includeUninitialized: true);
            SynchronizationContext.SetSynchronizationContext(_previousContext);
        }

        [Test]
        public void Stop_WritesTheFinalFrame()
        {
            var (session, output) = Start("final-frame");

            _mainThread.RunUntilCompleted(session.StopAsync());

            Assert.That(Frames(output), Is.EqualTo(new[] { Time.frameCount }));
            Assert.That(output.CloseCount, Is.EqualTo(1));
            Assert.That(_ctx.Status, Is.EqualTo(RecorderStatus.Stopped));
        }

        [Test]
        public void StopDuringStop_EndsTheRecordOnce()
        {
            var (session, output) = Start("stop-during-stop");

            var stop = session.StopAsync();
            var secondStop = session.StopAsync();
            _mainThread.RunUntilCompleted(stop);

            Assert.That(secondStop, Is.SameAs(stop));
            Assert.That(session.StopAsync().IsCompleted);
            Assert.That(_module.Stopped, Is.EqualTo(1));
            Assert.That(Frames(output), Has.Count.EqualTo(1));
            Assert.That(output.CloseCount, Is.EqualTo(1));
        }

        // E.g. exiting play mode while a record stops: the record ends at once, with what was recorded.
        [Test]
        public void AbortDuringStop_EndsTheRecordAtOnce_ThenTheStopCompletes()
        {
            var (session, output) = Start("abort-during-stop");
            _ctx.CurrentRecord.RecordTimelessManagedSample(new Marker { Label = "recorded" });

            var stop = session.StopAsync();
            Assume.That(stop.IsCompleted, Is.False, "The stop did not wait for the threads.");
            session.Abort();

            Assert.That(_ctx.Status, Is.EqualTo(RecorderStatus.Stopped));
            Assert.That(_ctx.CurrentRecord, Is.Null);
            Assert.That(Markers(output), Is.EqualTo(new[] { "recorded" }));
            Assert.That(Frames(output), Has.Count.EqualTo(1));
            Assert.That(output.CloseCount, Is.EqualTo(1));

            _mainThread.RunUntilCompleted(stop);
            Assert.That(_module.Stopped, Is.EqualTo(1));
            Assert.That(output.CloseCount, Is.EqualTo(1));
        }

        // The next record can start before the aborted stop resumes: resuming, it leaves the new record alone.
        [Test]
        public void StartAfterAnAbortDuringStop_IsLeftAloneByTheResumingStop()
        {
            var (first, firstOutput) = Start("first");
            var stop = first.StopAsync();
            Assume.That(stop.IsCompleted, Is.False, "The stop did not wait for the threads.");
            first.Abort();
            var (second, secondOutput) = Start("second");

            _mainThread.RunUntilCompleted(stop);

            Assert.That(_ctx.Status, Is.EqualTo(RecorderStatus.Recording));
            Assert.That(_ctx.CurrentRecord.Metadata.Name, Is.EqualTo("second"));
            Assert.That(_module.Stopped, Is.EqualTo(1));

            _ctx.CurrentRecord.RecordTimelessManagedSample(new Marker { Label = "after the restart" });
            _mainThread.RunUntilCompleted(second.StopAsync());

            Assert.That(Markers(secondOutput), Is.EqualTo(new[] { "after the restart" }));
            Assert.That(Frames(secondOutput), Has.Count.EqualTo(1));
            Assert.That(Markers(firstOutput), Is.Empty);
            Assert.That(firstOutput.CloseCount, Is.EqualTo(1));
        }

        [Test]
        public void StartRightAfterStop_RecordsIndependently()
        {
            var (first, firstOutput) = Start("first");
            _ctx.CurrentRecord.RecordTimelessManagedSample(new Marker { Label = "first" });
            _mainThread.RunUntilCompleted(first.StopAsync());

            var (second, secondOutput) = Start("second");
            _ctx.CurrentRecord.RecordTimelessManagedSample(new Marker { Label = "second" });
            _mainThread.RunUntilCompleted(second.StopAsync());

            Assert.That(Markers(firstOutput), Is.EqualTo(new[] { "first" }));
            Assert.That(Markers(secondOutput), Is.EqualTo(new[] { "second" }));
            Assert.That(Frames(secondOutput), Has.Count.EqualTo(1));
            Assert.That(secondOutput.Samples().Where(sample => sample.Payload.Is(RecordMetadataSample.Descriptor))
                .Select(sample => sample.Payload.Unpack<RecordMetadataSample>().Name), Is.EqualTo(new[] { "second" }));
        }

        // Each record gets back the modules disabled during the previous one, and logs its own failures.
        [Test]
        public void StartRightAfterStop_RetriesAndReportsAgainAModuleThatFailed()
        {
            _module.ThrowOnStart = true;
            using var logs = new LogCapture();

            var (first, _) = Start("first");
            Assert.That(_ctx.Faults.IsDisabled(_module));
            _mainThread.RunUntilCompleted(first.StopAsync());
            Start("second");

            Assert.That(_module.Started, Is.EqualTo(2));
            // Logged in full once per recording; the health summary of the first recording quotes it again.
            Assert.That(logs.Messages.Count(message =>
                    message.Contains("failed during StartRecording") && !message.Contains("Recording health:")),
                Is.EqualTo(2));
        }

        // The application may be killed while paused.
        [Test]
        public void ApplicationPause_WritesAndFlushesEverythingRecorded()
        {
            var (session, output) = Start("pause");
            // Timestamped far ahead: the writer thread leaves it for the end of the record.
            _ctx.CurrentRecord.RecordTimestampedManagedSample(new Marker { Label = "before the pause" },
                ulong.MaxValue / 2);

            session.OnApplicationPaused();

            Assert.That(Markers(output, output.FlushedLength), Is.EqualTo(new[] { "before the pause" }));
        }

        private (RecordingSession Session, MemoryDataWriter Output) Start(string name)
        {
            var output = new MemoryDataWriter();
            var session = new RecordingSession(_ctx, new RecordMetadata(name, "", DateTime.UtcNow), _ => output);
            _sessions.Add(session);
            session.Start();
            return (session, output);
        }

        private static IEnumerable<string> Markers(MemoryDataWriter output, long length = long.MaxValue) =>
            output.Samples(length).Where(sample => sample.Payload.Is(Marker.Descriptor))
                .Select(sample => sample.Payload.Unpack<Marker>().Label);

        private static List<int> Frames(MemoryDataWriter output) =>
            output.Samples().Where(sample => sample.Payload.Is(Frame.Descriptor))
                .Select(sample => sample.Payload.Unpack<Frame>().FrameNumber).ToList();

        private sealed class CountingModule : RecorderModule
        {
            public bool ThrowOnStart;
            public int Started;
            public int Stopped;

            protected override void OnStartRecording(RecorderContext ctx)
            {
                Started++;
                if (ThrowOnStart)
                    throw new InvalidOperationException("Test failure.");
            }

            protected override void OnStopRecording(RecorderContext ctx) => Stopped++;
        }

        // Runs the continuations posted to it on the test thread, when asked, as Unity runs them on the main thread.
        private sealed class MainThreadContext : SynchronizationContext
        {
            private readonly BlockingCollection<(SendOrPostCallback Callback, object State)> _posted = new();

            public override void Post(SendOrPostCallback d, object state) => _posted.Add((d, state));

            public void RunUntilCompleted(Task task)
            {
                while (!task.IsCompleted)
                {
                    Assert.That(_posted.TryTake(out var posted, 5000), "The task never completed.");
                    posted.Callback(posted.State);
                }

                task.GetAwaiter().GetResult();
            }
        }
    }
}
