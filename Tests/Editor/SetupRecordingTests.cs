using System;
using System.Collections.Generic;
using System.Linq;
using Google.Protobuf;
using NUnit.Framework;
using PLUME.Base.Hooks;
using PLUME.Base.Module.Unity;
using PLUME.Base.Module.Unity.Timing;
#if VR_MODULE_ENABLED
using PLUME.Base.Module.Unity.XR;
#endif
using PLUME.Core.Object.SafeRef;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module;
using PLUME.Core.Settings;
using PLUME.Sample.Unity;
using PLUME.Sample.Unity.Settings;
using UnityEngine;
using RecordMetadata = PLUME.Core.Recorder.RecordMetadata;

namespace Tests.Editor
{
    /// <summary>
    /// The setup of the experiment: the application and the system in the record's metadata, then the display, quality,
    /// time and XR settings at the start, at keyframes and when they change.
    /// </summary>
    [TestFixture]
    public class SetupRecordingTests
    {
        private RecorderContext _ctx;
        private FrameStepperHarness _frames;
        private IRecorderModule _module;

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
        }

        [Test]
        public void Metadata_DescribesTheApplicationAndTheSystem_WithoutNamingTheMachine()
        {
            var metadata = new RecordMetadata("setup", "", DateTime.UtcNow).ToPayload();

            Assert.That(metadata.Application.UnityVersion, Is.EqualTo(Application.unityVersion));
            Assert.That(metadata.Application.Platform, Is.EqualTo(Application.platform.ToString()));
            Assert.That(metadata.Application.ScriptingBackend, Is.EqualTo("Mono"));
            Assert.That(metadata.System.DeviceModel, Is.EqualTo(SystemInfo.deviceModel));
            Assert.That(metadata.System.ProcessorCount, Is.EqualTo(SystemInfo.processorCount));
            Assert.That(metadata.System.GraphicsDeviceType, Is.EqualTo(SystemInfo.graphicsDeviceType.ToString()));
            Assert.That(metadata.System.Locale, Is.EqualTo(System.Globalization.CultureInfo.CurrentCulture.Name));
            Assert.That(metadata.UtcOffset,
                Is.EqualTo((int)TimeZoneInfo.Local.GetUtcOffset(DateTime.UtcNow).TotalMinutes));

            Assume.That(SystemInfo.deviceName, Is.Not.Empty);
            Assume.That(SystemInfo.deviceUniqueIdentifier, Is.Not.Empty);
            var recorded = metadata.ToString();
            Assert.That(recorded, Does.Not.Contain(SystemInfo.deviceName));
            Assert.That(recorded, Does.Not.Contain(SystemInfo.deviceUniqueIdentifier));
        }

        // The test assembly is not hooked: the notification of the setter is sent as hooked code sends it.
        [Test]
        public void VSyncChange_IsRecordedWithTheQualitySettings()
        {
            var vSyncCount = QualitySettings.vSyncCount;
            try
            {
                QualitySettings.vSyncCount = 0;
                Start(new QualitySettingsRecorderModule());

                QualitySettings.vSyncCount = 2;
                RenderSettingsHooks.NotifyQualitySettingsChanged();
                RenderSettingsHooks.NotifyQualitySettingsChanged();

                Assert.That(Recorded<QualitySettingsUpdate>().Select(s => s.VSyncCount), Is.EqualTo(new[] { 0, 2 }));
            }
            finally
            {
                QualitySettings.vSyncCount = vSyncCount;
            }
        }

        [Test]
        public void TimeSettings_AreRecordedWhenTheyChange()
        {
            var fixedDeltaTime = Time.fixedDeltaTime;
            var targetFrameRate = Application.targetFrameRate;
            try
            {
                Time.fixedDeltaTime = 0.02f;
                Application.targetFrameRate = -1;
                // Unity 6 reads the time step back rounded.
                var firstSettings = (Time.fixedDeltaTime, Application.targetFrameRate);
                Start(new TimeRecorderModule(), false);

                var first = CollectTimeUpdate();
                var unchanged = CollectTimeUpdate();
                Time.fixedDeltaTime = 0.01f;
                Application.targetFrameRate = 30;
                var changedSettings = (Time.fixedDeltaTime, Application.targetFrameRate);
                var changed = CollectTimeUpdate();

                Assert.That((first.FixedDeltaTime, first.TargetFrameRate), Is.EqualTo(firstSettings));
                Assert.That(unchanged.HasFixedDeltaTime || unchanged.HasTargetFrameRate, Is.False);
                Assert.That((changed.FixedDeltaTime, changed.TargetFrameRate), Is.EqualTo(changedSettings));
            }
            finally
            {
                Time.fixedDeltaTime = fixedDeltaTime;
                Application.targetFrameRate = targetFrameRate;
            }
        }

        [Test]
        public void Screen_IsRecordedAtTheStartAndAtKeyframes_OnlyOnChangeOtherwise()
        {
            Start(new ScreenRecorderModule());
            _frames.RunFrame(keyframe: true);

            var screens = Recorded<ScreenUpdate>();
            Assert.That(screens, Has.Count.EqualTo(2));
            Assert.That(screens, Is.All.EqualTo(ScreenRecorderModule.GetScreen()));
            Assert.That((screens[0].WindowWidth, screens[0].WindowHeight),
                Is.EqualTo(((uint)Screen.width, (uint)Screen.height)));
        }

#if VR_MODULE_ENABLED
        [Test]
        public void XRSettings_AreNotRecordedWithoutXR()
        {
            Start(new XRSettingsRecorderModule());
            _frames.RunFrame(keyframe: true);

            Assert.That(Recorded<XRSettingsUpdate>(), Is.Empty);
        }
#endif

        private void Start(IRecorderModule module, bool create = true)
        {
            _module = module;
            _ctx = new RecorderContext(new List<IRecorderModule> { module }.AsReadOnly(), new SafeRefProvider(),
                new InMemorySettingsProvider());
            _frames = new FrameStepperHarness(_ctx);
            // The time module's creation injects its step into the player loop, which the test does without.
            if (create)
                module.Create(_ctx);
            _ctx.Status = RecorderStatus.Recording;
            module.StartRecording(_ctx);
        }

        private List<T> Recorded<T>() where T : IMessage<T>, new() => _frames.Record.TakeTimestampedSamples()
            .Where(s => s.Payload.Is(new T().Descriptor))
            .Select(s => s.Payload.Unpack<T>())
            .ToList();

        private TimeUpdate CollectTimeUpdate() =>
            _frames.RunFrameSamples().Single(data => data.Is(TimeUpdate.Descriptor)).Unpack<TimeUpdate>();
    }
}
