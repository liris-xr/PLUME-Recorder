using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using PLUME.Core;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module;
using PLUME.Core.Recorder.Writer;
using PLUME.Sample.Common;
using Unity.Collections;
using UnityEngine;
using Object = UnityEngine.Object;
using RecordMetadata = PLUME.Core.Recorder.RecordMetadata;

namespace Tests.Editor
{
    /// <summary>
    /// The failures and data losses of a recording are kept with it and logged, once each with what is needed to
    /// investigate them, then summed up when it stops. Nothing of it is written in the record.
    /// </summary>
    [TestFixture]
    public class RecordingHealthTests
    {
        private const string DroppedFrameKey = "FrameRecorderModule.SerializeFrame";
        private const string DroppedFrameMessage = "Failed to serialize a frame. The frame is dropped from the record.";

        private string _name;
        private Clock _clock;
        private Record _record;

        [SetUp]
        public void SetUp()
        {
            _name = $"health-test-{System.Guid.NewGuid():N}";
            _clock = new Clock();
            _record = new Record(_clock, new RecordMetadata(_name, "", DateTime.UtcNow), Allocator.Persistent);
        }

        [TearDown]
        public void TearDown()
        {
            ErrorReporter.Reset(new RecordingHealth(null));
            _record.Dispose();
            foreach (var file in Directory.GetFiles(Application.persistentDataPath, $"{_name}*"))
                File.Delete(file);
        }

        [Test]
        public void ModuleThrowingDuringAFramePhase_LeavesAFaultWithItsModulePhaseAndTime()
        {
            var health = StartRecording();
            var before = _record.Time;
            // What the frame loop does when a module throws in a phase.
            using (new LogCapture())
                new ModuleFaults().Disable(new FailingModule(), "Update", new InvalidOperationException("Failed"));
            var after = _record.Time;

            var fault = health.Issues.Single();
            Assert.AreEqual("FailingModule.Update", fault.Key);
            Assert.That(fault.Message, Does.Contain("disabled until the end of the recording"));
            Assert.That(fault.Time, Is.InRange(before, after));
            Assert.AreEqual(1, fault.Count);
            Assert.That(Markers(), Is.Empty, "The health is not written in the record.");
        }

        [Test]
        public void ObjectFailure_IsLoggedInOneEntry_WithItsObjectRecordTimeAndException()
        {
            StartRecording();
            var root = new GameObject("Root");
            var child = new GameObject("Child");
            child.transform.SetParent(root.transform);
            var collider = child.AddComponent<BoxCollider>();
            try
            {
                using var logs = new LogCapture();
                ModuleFaults.ReportObjectFailure(new FailingModule(), "Update",
                    new InvalidOperationException("Broken collider"), collider);

                var entry = logs.Messages.Single(message => message.Contains("FailingModule failed during Update"));
                Assert.That(entry, Does.Contain("Object: 'Root/Child' (BoxCollider) in scene"));
                Assert.That(entry, Does.Contain("Record time: "));
                Assert.That(entry, Does.Contain("InvalidOperationException: Broken collider"));
            }
            finally
            {
                Object.DestroyImmediate(root);
            }

            Assert.That(Markers(), Is.Empty);
        }

        [Test]
        public void DroppedFrames_AreAllCountedButLoggedOnce()
        {
            var health = StartRecording();

            using (var logs = new LogCapture())
            {
                for (var i = 0; i < 3; i++)
                    ErrorReporter.Report(DroppedFrameKey, DroppedFrameMessage, new InvalidOperationException("frame"));

                Assert.That(logs.Messages, Has.Exactly(1).Contains(DroppedFrameMessage));
            }

            Assert.AreEqual(3, health.Issues.Single().Count);
            Assert.That(Markers(), Is.Empty);
        }

        [Test]
        public void Summary_ListsEachFailureWithItsCount_AndWhetherTheRecordWasClosedCleanly()
        {
            var health = StartRecording();
            Assert.AreEqual("Recording health: no failure, the record was not closed cleanly: its end may be missing.",
                health.Summary());

            using (new LogCapture())
            {
                for (var i = 0; i < 3; i++)
                    ErrorReporter.Report(DroppedFrameKey, DroppedFrameMessage, new InvalidOperationException("frame"));
            }

            health.MarkClosedCleanly();
            var summary = health.Summary();
            Assert.That(summary, Does.StartWith("Recording health: 1 failure(s), the record was closed cleanly."));
            Assert.That(summary, Does.Contain($"- {DroppedFrameKey}: 3 time(s) since "));
            Assert.That(summary, Does.Contain(DroppedFrameMessage));
        }

        [Test]
        public void StoppingTheWriter_ClosesTheRecordCleanly()
        {
            var health = StartRecording();
            var dispatcher = new DataDispatcher(_record, new MemoryDataWriter());
            Assert.IsFalse(health.ClosedCleanly);

            dispatcher.Stop();

            Assert.IsTrue(health.ClosedCleanly);
            Assert.That(health.Issues, Is.Empty);
        }

        [Test]
        public void EachRecording_KeepsAndLogsItsOwnFailures()
        {
            var first = StartRecording();
            var second = new RecordingHealth(null);

            using (var logs = new LogCapture())
            {
                ErrorReporter.Report(DroppedFrameKey, DroppedFrameMessage, new InvalidOperationException("frame"));
                ErrorReporter.Reset(second);
                Assert.That(second.Issues, Is.Empty);
                ErrorReporter.Report(DroppedFrameKey, DroppedFrameMessage, new InvalidOperationException("frame"));

                Assert.That(logs.Messages, Has.Exactly(2).Contains(DroppedFrameMessage));
            }

            Assert.AreEqual(1, first.Issues.Single().Count);
            Assert.AreEqual(1, second.Issues.Single().Count);
        }

        [Test]
        public void ModuleThatFailedToInitialize_IsReportedInEachRecording()
        {
            var faults = new ModuleFaults();
            using (new LogCapture())
                faults.Disable(new FailingModule(), "Create", new InvalidOperationException("Create failed"), true);

            for (var recording = 0; recording < 2; recording++)
            {
                var health = new RecordingHealth(null);
                ErrorReporter.Reset(health);
                faults.ResetForNewRecording();

                Assert.That(health.Issues.Select(issue => issue.Key), Is.EqualTo(new[] { "FailingModule.Disabled" }));
            }
        }

        private RecordingHealth StartRecording()
        {
            var health = new RecordingHealth(_record);
            ErrorReporter.Reset(health);
            _clock.Start();
            return health;
        }

        private IEnumerable<(ulong Time, string Label)> Markers() => _record.TakeTimestampedSamples()
            .Where(sample => sample.Payload.Is(Marker.Descriptor))
            .Select(sample => (sample.Timestamp, sample.Payload.Unpack<Marker>().Label));

        private class FailingModule : IRecorderModule
        {
            void IRecorderModule.Create(RecorderContext ctx)
            {
            }

            void IRecorderModule.Destroy(RecorderContext ctx)
            {
            }

            void IRecorderModule.Awake(RecorderContext ctx)
            {
            }

            void IRecorderModule.StartRecording(RecorderContext ctx)
            {
            }

            void IRecorderModule.StopRecording(RecorderContext ctx)
            {
            }
        }
    }
}
