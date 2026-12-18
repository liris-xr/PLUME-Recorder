using System.Collections.Generic;
using System.Linq;
using Google.Protobuf;
using NUnit.Framework;
using PLUME.Base.Module.Unity.Session;
using PLUME.Core.Object.SafeRef;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module;
using PLUME.Core.Settings;
using PLUME.Sample.Unity;
using UnityEngine;
#if OPENXR_1_11_ENABLED
using PLUME.Base.Module.Unity.XR;
using UnityEngine.XR.OpenXR.Features.Extensions.PerformanceSettings;
#endif

namespace Tests.Editor
{
    /// <summary>
    /// The context of the session: whether the user could see and use the application, the frame timings, the battery
    /// and the XR device's performance.
    /// </summary>
    [TestFixture]
    public class SessionContextRecordingTests
    {
        private RecorderContext _ctx;
        private FrameStepperHarness _frames;
        private IRecorderModule _module;

        [TearDown]
        public void TearDown()
        {
            if (_module == null)
                return;

            _ctx.Status = RecorderStatus.Stopped;
            _module.StopRecording(_ctx);
            _module.Destroy(_ctx);
            _module = null;
            _frames.Dispose();
        }

        [Test]
        public void SessionState_IsRecordedAtTheStartAndAtKeyframes_OnlyOnChangeOtherwise()
        {
            Start(new SessionStateRecorderModule());
            // The first frame is a keyframe.
            _frames.RunFrame();
            _frames.RunFrame();
            _frames.RunFrame(keyframe: true);

            var states = Recorded<SessionStateUpdate>();
            Assert.That(states, Has.Count.EqualTo(3));
            Assert.That(states[0].ApplicationFocused, Is.EqualTo(Application.isFocused));
            // Without XR running: unknown.
            Assert.That(states[0].HasXrFocused || states[0].HasUserPresent, Is.False);
            Assert.That(states, Is.All.EqualTo(states[0]));
        }

        [Test]
        public void FrameStats_AreTheMeanAndMaximum_CpuAndGpuOnlyWhenMeasured()
        {
            var frameTime = new FrameStatsRecorderModule.TimeAggregate();
            frameTime.Add(10_000.4);
            frameTime.Add(30_000);
            var recorderTime = new FrameStatsRecorderModule.TimeAggregate();
            recorderTime.Add(120);
            var gpuTime = new FrameStatsRecorderModule.TimeAggregate();
            gpuTime.Add(8_000);
            var sample = new FrameStats { CpuTimeMean = 1, CpuTimeMax = 1 };

            FrameStatsRecorderModule.Fill(sample, frameTime, default, gpuTime, recorderTime);

            Assert.That((sample.FrameTimeMean, sample.FrameTimeMax), Is.EqualTo((20_000u, 30_000u)));
            Assert.That(sample.HasCpuTimeMean || sample.HasCpuTimeMax, Is.False);
            Assert.That((sample.GpuTimeMean, sample.GpuTimeMax), Is.EqualTo((8_000u, 8_000u)));
            Assert.That((sample.RecorderTimeMean, sample.RecorderTimeMax), Is.EqualTo((120u, 120u)));
        }

        [Test]
        public void Battery_IsRecordedAtTheStartAndAtKeyframes_NeverWithoutOne()
        {
            Start(new BatteryRecorderModule());
            // The first frame is a keyframe.
            _frames.RunFrame();
            _frames.RunFrame(keyframe: true);

            var batteries = Recorded<BatteryUpdate>();
            if (SystemInfo.batteryLevel < 0)
                Assert.That(batteries, Is.Empty);
            else
                Assert.That(batteries.Select(b => b.Level),
                    Has.Count.EqualTo(3).And.All.EqualTo((uint)(SystemInfo.batteryLevel * 100 + 0.5f)));
        }

        [Test]
        public void BatteryStatus_IsMapped()
        {
            Assert.That(BatteryRecorderModule.ToPayload(UnityEngine.BatteryStatus.Charging),
                Is.EqualTo(PLUME.Sample.Unity.BatteryStatus.Charging));
            Assert.That(BatteryRecorderModule.ToPayload(UnityEngine.BatteryStatus.Unknown),
                Is.EqualTo(PLUME.Sample.Unity.BatteryStatus.Unknown));
        }

#if OPENXR_1_11_ENABLED
        [Test]
        public void XRPerformanceNotification_KeepsTheLevelReached()
        {
            var sample = XRPerformanceRecorderModule.ToSample(new PerformanceChangeNotification
            {
                domain = PerformanceDomain.Gpu, subDomain = PerformanceSubDomain.Thermal,
                fromLevel = PerformanceNotificationLevel.Normal, toLevel = PerformanceNotificationLevel.Warning
            });

            Assert.That((sample.Domain, sample.SubDomain, sample.Level), Is.EqualTo(
                (XRPerformanceDomain.Gpu, XRPerformanceSubDomain.Thermal, XRPerformanceLevel.Warning)));
        }
#endif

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

        private List<T> Recorded<T>() where T : IMessage<T>, new() => _frames.Record.TakeTimestampedSamples()
            .Where(s => s.Payload.Is(new T().Descriptor))
            .Select(s => s.Payload.Unpack<T>())
            .ToList();
    }
}
