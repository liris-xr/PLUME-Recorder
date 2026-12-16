using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using PLUME.Core.Object.SafeRef;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Core.Settings;
using Unity.Collections;

namespace Tests.Editor
{
    /// <summary>
    /// Which Unity frames are recorded, which of them are keyframes, and the order in which the modules collect them.
    /// </summary>
    [TestFixture]
    public class FrameStepperTests
    {
        private const ulong Second = 1_000_000_000;
        private const ulong FrameDuration = Second / 100; // Unity frames at 100 Hz

        private LoggingModule _module;
        private RecorderContext _ctx;
        private Record _record;
        private BlockingCollection<FrameInfo> _frameQueue;
        private ulong _time;
        private int _frameNumber;

        [SetUp]
        public void SetUp()
        {
            _module = new LoggingModule();
            _ctx = new RecorderContext(new List<IRecorderModule> { _module }.AsReadOnly(), new SafeRefProvider(),
                new InMemorySettingsProvider());
            _record = new Record(new Clock(), new RecordMetadata("frames", "", DateTime.UtcNow), Allocator.Persistent);
            _ctx.CurrentRecord = _record;
            _ctx.Status = RecorderStatus.Recording;
            _frameQueue = new BlockingCollection<FrameInfo>();
            _frameNumber = 0;
        }

        [TearDown]
        public void TearDown()
        {
            _frameQueue.Dispose();
            _record.Dispose();
        }

        [Test]
        public void Frames_AreRecordedAtTheUpdateRate()
        {
            var stepper = NewStepper(updateInterval: Second / 30);

            var recorded = Enumerable.Range(0, 100).Count(i => Step(stepper, (ulong)i * FrameDuration).Count > 0);

            Assert.That(recorded, Is.EqualTo(30), "A second of 100 Hz frames should record 30 frames.");
        }

        [Test]
        public void FramesAfterAHitch_AreRecordedAtTheUpdateRate_WithoutCatchingUp()
        {
            var stepper = NewStepper(updateInterval: Second / 30);
            for (var i = 0; i < 10; i++)
                Step(stepper, (ulong)i * FrameDuration);

            var hitchEnd = 9 * FrameDuration + Second / 5;
            Assert.That(Step(stepper, hitchEnd, Second / 5), Is.Not.Empty);
            var recorded = Enumerable.Range(1, 10)
                .Count(i => Step(stepper, hitchEnd + (ulong)i * FrameDuration).Count > 0);

            // The frame after the hitch is due at once, then the update rate resumes.
            Assert.That(recorded, Is.EqualTo(4), "100 ms after the hitch should record 1 + 3 frames, not all 10.");
        }

        [Test]
        public void Keyframes_AreRecordedAtTheKeyframeInterval()
        {
            var stepper = NewStepper(keyframeInterval: Second);
            var keyframes = new List<int>();

            for (var i = 0; i <= 250; i++)
            {
                keyframes.AddRange(Step(stepper, (ulong)i * FrameDuration).Where(f => f.IsKeyframe)
                    .Select(f => f.FrameNumber));
                // As the record's writer, which starts the keyframe's segment.
                _record.RemoveKeyframe();
            }

            Assert.That(keyframes, Is.EqualTo(new[] { 0, 100, 200 }));
        }

        // The size of the keyframe and of its segment are measured by the record's writer.
        [Test]
        public void KeyframePastTheInterval_WaitsUntilKeyframesTakeAtMostTheirShareOfTheRecord()
        {
            var stepper = NewStepper(keyframeInterval: Second, maxKeyframeShare: 0.1f);
            Assert.That(Step(stepper, 0).Single().IsKeyframe);

            Assert.That(Step(stepper, Second), Has.None.Matches<FrameInfo>(f => f.IsKeyframe),
                "The first keyframe is not written yet.");
            _record.RemoveKeyframe();
            _record.SetKeyframeSize(100);
            _record.SetSegmentSize(500);
            Assert.That(Step(stepper, Second + FrameDuration), Has.None.Matches<FrameInfo>(f => f.IsKeyframe),
                "The keyframe takes 20% of its segment.");

            _record.SetSegmentSize(1000);
            Assert.That(Step(stepper, Second + 2 * FrameDuration), Has.Some.Matches<FrameInfo>(f => f.IsKeyframe));
        }

        // The frame holds the changes, the snapshot the full state, which a reader playing the record through skips.
        [Test]
        public void LaterKeyframe_IsASnapshotQueuedJustAfterTheFrameOfItsChanges()
        {
            var stepper = NewStepper(keyframeInterval: Second);
            Step(stepper, 0);
            _record.RemoveKeyframe();
            _module.Calls.Clear();

            var frames = Step(stepper, Second);

            Assert.That(frames.Select(f => (f.Timestamp, f.FrameNumber, f.IsKeyframe, f.IsSnapshot)),
                Is.EqualTo(new[] { (Second, 1, false, false), (Second + 1, 1, true, true) }));
            Assert.That(_record.TryPeekKeyframe(out var announced) && announced.IsSnapshot,
                "The snapshot should start the keyframe's segment.");
            Assert.That(_module.Calls, Is.EqualTo(new[]
            {
                "EarlyUpdate", "PreUpdate", "Update", "PreLateUpdate", "PostLateUpdate",
                "BeforeEnqueue 1", "Sweep", "Enqueue 1", "AfterEnqueue 1",
                "BeforeEnqueue 1 snapshot", "Enqueue 1 snapshot", "AfterEnqueue 1 snapshot"
            }), "Every object should be checked for destruction before the keyframe recreates them.");
        }

        private FrameStepper NewStepper(ulong updateInterval = 0, ulong keyframeInterval = 0,
            float maxKeyframeShare = 1)
        {
            var stepper = new FrameStepper(_ctx, _frameQueue, () => _time, updateInterval, keyframeInterval,
                maxKeyframeShare);
            stepper.StartRecording();
            return stepper;
        }

        // A Unity frame starting at the given time, the previous one having lasted the given duration.
        private List<FrameInfo> Step(FrameStepper stepper, ulong time, ulong previousFrameDuration = FrameDuration)
        {
            _time = time;
            stepper.EarlyUpdate(previousFrameDuration);
            stepper.PreUpdate();
            stepper.Update();
            stepper.PreLateUpdate();
            stepper.PostLateUpdate(_frameNumber++);

            var frames = new List<FrameInfo>();
            while (_frameQueue.TryTake(out var frame))
                frames.Add(frame);
            return frames;
        }

        private class LoggingModule : FrameDataRecorderModule<NoFrameData>, IObjectRecorderModule
        {
            public readonly List<string> Calls = new();

            Type IObjectRecorderModule.ObjectType => typeof(UnityEngine.GameObject);

            protected override void OnEarlyUpdate(ulong deltaTime, RecorderContext ctx) => Calls.Add("EarlyUpdate");
            protected override void OnPreUpdate(ulong deltaTime, RecorderContext ctx) => Calls.Add("PreUpdate");
            protected override void OnUpdate(ulong deltaTime, RecorderContext ctx) => Calls.Add("Update");
            protected override void OnPreLateUpdate(ulong deltaTime, RecorderContext ctx) => Calls.Add("PreLateUpdate");
            protected override void OnPostLateUpdate(ulong deltaTime, RecorderContext ctx) =>
                Calls.Add("PostLateUpdate");

            protected override void BeforeCollectFrameData(FrameInfo frame, RecorderContext ctx) =>
                Calls.Add($"BeforeEnqueue {Describe(frame)}");

            protected override NoFrameData CollectFrameData(FrameInfo frame, RecorderContext ctx)
            {
                Calls.Add($"Enqueue {Describe(frame)}");
                return null;
            }

            protected override void AfterCollectFrameData(FrameInfo frame, RecorderContext ctx) =>
                Calls.Add($"AfterEnqueue {Describe(frame)}");

            bool IObjectRecorderModule.StartRecordingObject(IObjectSafeRef objSafeRef, bool markCreated,
                RecorderContext ctx) => false;

            bool IObjectRecorderModule.StopRecordingObject(IObjectSafeRef objSafeRef, bool markDestroyed,
                RecorderContext ctx) => false;

            void IObjectRecorderModule.StopRecordingDestroyedObjects(RecorderContext ctx) => Calls.Add("Sweep");

            private static string Describe(FrameInfo frame) =>
                frame.IsSnapshot ? $"{frame.FrameNumber} snapshot" : frame.FrameNumber.ToString();
        }
    }
}
