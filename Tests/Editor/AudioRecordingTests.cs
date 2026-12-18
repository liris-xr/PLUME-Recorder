using System.Collections.Generic;
using System.Linq;
using Google.Protobuf;
using NUnit.Framework;
using PLUME.Base.Hooks;
using PLUME.Base.Module.Unity.Audio;
using PLUME.Core.Hooks;
using PLUME.Core.Object.SafeRef;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module;
using PLUME.Core.Settings;
using PLUME.Sample.Unity;
using PLUME.Sample.Unity.Settings;
using UnityEngine;
using Fixture = Tests.HooksFixture.HooksFixture;

namespace Tests.Editor
{
    /// <summary>
    /// The audio is recorded parametrically: the sources' settings, commands, seeks and schedules, the listeners and
    /// the audio settings. This editor assembly is not hooked: hooked calls go through the hooks fixture or call the
    /// hooks as hooked code does.
    /// </summary>
    [TestFixture]
    public class AudioRecordingTests
    {
        private RecorderContext _ctx;
        private IRecorderModule _module;
        private FrameStepperHarness _frames;
        private GameObject _go;
        private AudioClip _clip;

        [TearDown]
        public void TearDown()
        {
            if (_module != null)
            {
                _ctx.Status = RecorderStatus.Stopped;
                _module.StopRecording(_ctx);
                _module.Destroy(_ctx);
                _module = null;
            }

            _frames?.Dispose();
            _frames = null;
            if (_go != null)
                Object.DestroyImmediate(_go);
            if (_clip != null)
                Object.DestroyImmediate(_clip);
        }

        [Test]
        public void AudioHooks_AreAllRegistered()
        {
            var registry = new HooksRegistry();
            new AudioSourceHooks().RegisterHooks(registry);
            new AudioListenerHooks().RegisterHooks(registry);

            Assert.That(registry.Errors, Is.Empty);
        }

        [Test]
        public void AudioSourceSettings_AreRecordedWhenNotified()
        {
            var source = Record<AudioSource>(new AudioSourceRecorderModule());
            var created = Updates<AudioSourceUpdate>(_frames.RunFrameSamples()).Single();
            Assert.That(created.HasSpatialize && created.HasSpatializePostEffects && created.HasIgnoreListenerVolume &&
                        created.HasIgnoreListenerPause && created.HasVelocityUpdateMode && created.HasPlayOnAwake,
                Is.True, "The creation should record every setting.");

            source.ignoreListenerPause = true;
            source.velocityUpdateMode = UnityEngine.AudioVelocityUpdateMode.Fixed;
            ChangeHooks.NotifyChanged(source);
            var changed = Updates<AudioSourceUpdate>(_frames.RunFrameSamples()).Single();

            Assert.That(changed.IgnoreListenerPause, Is.True);
            Assert.That(changed.VelocityUpdateMode, Is.EqualTo(PLUME.Sample.Unity.AudioVelocityUpdateMode.Fixed));
            Assert.That(changed.HasVolume, Is.False, "Only the changed settings should be recorded.");
            Assert.That(changed.SpatialBlend, Is.Null, "The curves should only be read when set.");

            AudioSourceHooks.SetCustomCurveAndNotify(source, AudioSourceCurveType.SpatialBlend,
                AnimationCurve.Linear(0, 0, 1, 1));
            var curveSet = Updates<AudioSourceUpdate>(_frames.RunFrameSamples()).Single();

            Assert.That(curveSet.SpatialBlend, Is.Not.Null);
            Assert.That(curveSet.Spread, Is.Null);
        }

        [Test]
        public void Seek_IsRecordedAsTheSamplesTheSourceTook()
        {
            var source = Record<AudioSource>(new AudioSourceRecorderModule());
            source.clip = _clip = AudioClip.Create("clip", 44100, 1, 44100, false);
            _frames.RunFrame();

            Fixture.SetAudioSourceTime(source, 0.5f);
            var seek = Updates<AudioSourceEvent>(_frames.RunFrameSamples()).Single();

            Assert.That(seek.EventCase, Is.EqualTo(AudioSourceEvent.EventOneofCase.Seek));
            Assert.That(seek.Seek.TimeSamples, Is.EqualTo(source.timeSamples));
        }

        [Test]
        public void Keyframe_RecordsWhereAPlayingClipIs()
        {
            var source = Record<AudioSource>(new AudioSourceRecorderModule());
            source.clip = _clip = AudioClip.Create("clip", 441000, 1, 44100, false);
            source.Play();
            source.timeSamples = 22050;
            Assume.That(source.isPlaying, Is.True, "The audio should play in the editor.");
            Assert.That(Updates<AudioSourceUpdate>(_frames.RunFrameSamples()).Single().IsPlaying, Is.True);

            ChangeHooks.NotifyChanged(source);
            Assert.That(Updates<AudioSourceUpdate>(_frames.RunFrameSamples()).All(u => !u.HasTimeSamples), Is.True,
                "The position should only be recorded at keyframes.");

            var keyframe = Updates<AudioSourceUpdate>(_frames.RunFrameSamples(true)).Single();
            Assert.That(keyframe.HasTimeSamples, Is.True);
            Assert.That(keyframe.TimeSamples, Is.InRange(22050, source.timeSamples));
        }

        [Test]
        public void Keyframe_RecordsWhereAPausedClipIs_NotAStoppedOne()
        {
            var source = Record<AudioSource>(new AudioSourceRecorderModule());
            source.clip = _clip = AudioClip.Create("clip", 441000, 1, 44100, false);
            source.Play();
            source.timeSamples = 22050;
            Assume.That(source.isPlaying, Is.True, "The audio should play in the editor.");
            AudioSourceHooks.PauseAndNotify(source);
            _frames.RunFrame();

            var paused = Updates<AudioSourceUpdate>(_frames.RunFrameSamples(true)).Single();
            Assert.That(paused.IsPlaying, Is.False);
            Assert.That(paused.TimeSamples, Is.EqualTo(source.timeSamples).And.GreaterThanOrEqualTo(22050));

            AudioSourceHooks.StopAndNotify(source);
            Assert.That(Updates<AudioSourceUpdate>(_frames.RunFrameSamples(true)).Single().HasTimeSamples, Is.False);
        }

        // A source that does not play keeps the position last set, e.g. a clip that ended, and its next play starts
        // there: it is not paused there.
        [Test]
        public void Keyframe_DoesNotRecordThePositionOfAClipThatIsNotPaused()
        {
            var source = Record<AudioSource>(new AudioSourceRecorderModule());
            source.clip = _clip = AudioClip.Create("clip", 441000, 1, 44100, false);
            source.timeSamples = 22050;
            Assume.That(source.isPlaying, Is.False);
            Assume.That(source.timeSamples, Is.EqualTo(22050));
            _frames.RunFrame();

            Assert.That(Updates<AudioSourceUpdate>(_frames.RunFrameSamples(true)).Single().HasTimeSamples, Is.False);

            AudioSourceHooks.PauseAndNotify(source);
            Assert.That(Updates<AudioSourceUpdate>(_frames.RunFrameSamples(true)).Single().HasTimeSamples, Is.False,
                "Pausing a source that does not play should not pause it.");
        }

        [Test]
        public void ScheduledCommands_AreRecordedWithTheirDelayAfterTheEvent()
        {
            var source = Record<AudioSource>(new AudioSourceRecorderModule());
            source.clip = _clip = AudioClip.Create("clip", 44100, 1, 44100, false);
            _frames.RunFrame();

            AudioSourceHooks.PlayScheduledAndNotify(source, AudioSettings.dspTime + 2);
            AudioSourceHooks.SetScheduledEndTimeAndNotify(source, AudioSettings.dspTime + 3);
            var events = Updates<AudioSourceEvent>(_frames.RunFrameSamples());

            Assert.That(events.Select(e => e.EventCase), Is.EqualTo(new[]
            {
                AudioSourceEvent.EventOneofCase.PlayScheduled, AudioSourceEvent.EventOneofCase.SetScheduledEndTime
            }));
            Assert.That(events[0].PlayScheduled.Delay, Is.EqualTo(2).Within(0.1));
            Assert.That(events[1].SetScheduledEndTime.Delay, Is.EqualTo(3).Within(0.1));
            Assert.That(events[1].SetScheduledEndTime.DspTime - events[0].PlayScheduled.DspTime,
                Is.EqualTo(1).Within(0.1));
        }

        [Test]
        public void AudioListenerEnabled_IsPolled()
        {
            var listener = Record<AudioListener>(new AudioListenerRecorderModule());
            Assert.That(Updates<AudioListenerUpdate>(_frames.RunFrameSamples()).Single().Enabled, Is.True);
            Assert.That(_frames.RunFrame(), Is.Zero);

            listener.enabled = false;

            Assert.That(Updates<AudioListenerUpdate>(_frames.RunFrameSamples()).Single().Enabled, Is.False);
        }

        [Test]
        public void AudioSettingsAndListenerVolume_AreRecordedAtTheStartAndOnChange()
        {
            var volume = AudioListener.volume;
            try
            {
                using (var logs = new LogCapture())
                {
                    Start(new AudioSettingsRecorderModule());
                    Assert.That(logs.Messages, Is.Empty, "The project audio settings should be read.");
                }

                var started = Recorded();
                var settings = Updates<AudioSettingsUpdate>(started).Single();
                Assert.That(settings.SampleRate, Is.EqualTo(AudioSettings.outputSampleRate));
                Assert.That(settings.DspBufferSize, Is.EqualTo(AudioSettings.GetConfiguration().dspBufferSize));
                Assert.That(Updates<AudioListenerGlobalUpdate>(started).Single().Volume, Is.EqualTo(volume));

                // Hooked: the fixture's setter call notifies the change.
                Fixture.SetListenerVolume(volume * 0.5f);
                Assert.That(Updates<AudioListenerGlobalUpdate>(Recorded()).Single().Volume,
                    Is.EqualTo(volume * 0.5f));

                AudioListenerHooks.NotifyGlobalsChanged();
                Assert.That(Recorded(), Is.Empty, "An unchanged state should not be recorded.");
            }
            finally
            {
                AudioListener.volume = volume;
            }
        }

        private T Record<T>(IRecorderModule module) where T : Component
        {
            Start(module);
            _go = new GameObject("recorded");
            var component = _go.AddComponent<T>();
            ((IObjectRecorderModule)module).StartRecordingObject(
                _ctx.SafeRefProvider.GetOrCreateComponentSafeRef(component), true, _ctx);
            return component;
        }

        private void Start(IRecorderModule module)
        {
            _module = module;
            _ctx = new RecorderContext(new List<IRecorderModule> { module }.AsReadOnly(), new SafeRefProvider(),
                new InMemorySettingsProvider());
            _frames = new FrameStepperHarness(_ctx);
            module.Create(_ctx);
            _ctx.Status = RecorderStatus.Recording;
            module.StartRecording(_ctx);
        }

        private static List<T> Updates<T>(IEnumerable<Google.Protobuf.WellKnownTypes.Any> samples)
            where T : IMessage<T>, new() =>
            samples.Where(s => s.Is(new T().Descriptor)).Select(s => s.Unpack<T>()).ToList();

        private List<Google.Protobuf.WellKnownTypes.Any> Recorded() =>
            _frames.Record.TakeTimestampedSamples().Select(s => s.Payload).ToList();
    }
}
