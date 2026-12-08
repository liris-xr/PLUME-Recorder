#if INPUT_SYSTEM_ENABLED
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Google.Protobuf;
using NUnit.Framework;
using PLUME.Base.Module.Unity.Input;
using PLUME.Core.Object.SafeRef;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Core.Settings;
using PLUME.Sample.Unity;
using Unity.Collections;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Layouts;
using InputDeviceSample = PLUME.Sample.Unity.InputDevice;
using RecordMetadata = PLUME.Core.Recorder.RecordMetadata;

namespace Tests.Editor
{
    /// <summary>
    /// The input devices, and the controls each recorded action is bound to: a reader tells which device fed an action
    /// at any time, and whether the XR runtime reported it, from any keyframe.
    /// </summary>
    [TestFixture]
    public class InputDevicesRecordingTests : InputTestFixture
    {
        // An HMD as Unity's XR input reports it: its description holds its XR device descriptor.
        private static readonly InputDeviceDescription Hmd = new()
        {
            interfaceName = "XRInputV1",
            product = "Test HMD",
            manufacturer = "PLUME",
            capabilities = "{\"deviceName\":\"Test HMD\",\"manufacturer\":\"PLUME\",\"serialNumber\":\"SERIAL-42\"," +
                           "\"characteristics\":33,\"deviceId\":1,\"inputFeatures\":[{\"name\":\"CenterEyePosition\"," +
                           "\"usageHints\":[],\"featureType\":5,\"customSize\":0},{\"name\":\"IsTracked\"," +
                           "\"usageHints\":[],\"featureType\":1,\"customSize\":0},{\"name\":\"TrackingState\"," +
                           "\"usageHints\":[],\"featureType\":2,\"customSize\":0}]}"
        };

        private RecorderContext _ctx;
        private Record _record;
        private readonly List<IRecorderModule> _modules = new();

        public override void TearDown()
        {
            if (_ctx != null)
            {
                _ctx.Status = RecorderStatus.Stopped;
                foreach (var module in _modules)
                {
                    module.StopRecording(_ctx);
                    module.Destroy(_ctx);
                }

                _record.Dispose();
            }

            _modules.Clear();
            base.TearDown();
        }

        [Test]
        public void ScriptCreatedDevices_AreRecordedConnected_ThenRemoved()
        {
            var keyboard = InputSystem.AddDevice<Keyboard>();
            Start(new InputDevicesRecorderModule());

            var gamepad = InputSystem.AddDevice<Gamepad>();
            InputSystem.SetDeviceUsage(gamepad, CommonUsages.LeftHand);
            InputSystem.RemoveDevice(gamepad);
            Keyframe();

            var devices = Recorded<InputDeviceSample>();
            Assert.That(devices.Select(d => (d.Id, d.Connected, d.Layout, string.Join(",", d.Usages))), Is.EqualTo(new[]
            {
                ((uint)keyboard.deviceId, true, "Keyboard", ""),
                ((uint)gamepad.deviceId, true, "Gamepad", ""),
                ((uint)gamepad.deviceId, true, "Gamepad", "LeftHand"),
                ((uint)gamepad.deviceId, false, "Gamepad", "LeftHand"),
                ((uint)keyboard.deviceId, true, "Keyboard", "")
            }));
            Assert.That(devices.Select(d => d.Native), Is.All.False);
        }

        [Test]
        public void DeviceReportedByTheRuntime_IsNative_WithItsXRCharacteristics_ButNotItsSerial()
        {
            Start(new InputDevicesRecorderModule());

            ReportNativeDevice(Hmd);
            InputSystem.Update();

            var hmd = Recorded<InputDeviceSample>().Single();
            Assert.That(hmd.Native, Is.True);
            Assert.That(hmd.BaseLayouts, Does.Contain("XRHMD"));
            Assert.That((hmd.InterfaceName, hmd.Product, hmd.Manufacturer),
                Is.EqualTo(("XRInputV1", "Test HMD", "PLUME")));
            Assert.That(hmd.XrCharacteristics,
                Is.EqualTo(new[] { XRDeviceCharacteristic.HeadMounted, XRDeviceCharacteristic.TrackedDevice }));
            Assert.That(hmd.ToString(), Does.Not.Contain("SERIAL-42"));
        }

        [Test]
        public void TrackingStateOfADeviceOfTheXRRuntime_IsRecordedAtEachChange()
        {
            Start(new InputDevicesRecorderModule());
            ReportNativeDevice(Hmd);
            InputSystem.Update();
            var trackingState = InputSystem.devices.Single()["trackingState"];

            foreach (var flags in new[] { 3, 3, 2 })
            {
                InputSystem.QueueDeltaStateEvent(trackingState, flags);
                InputSystem.Update();
            }

            Assert.That(Recorded<InputDeviceTrackingState>().Select(s => (s.Position, s.Rotation)),
                Is.EqualTo(new[] { (false, false), (true, true), (false, true) }));
        }

        [Test]
        public void Metadata_TellsTheInputTestFrameworkIsLoaded() => Assert.That(
            new RecordMetadata("input", "", DateTime.UtcNow).ToPayload().Application.InputTestFramework, Is.True);

        [Test]
        public void ReconnectedDevice_IsRecordedRemoved_ThenConnectedWithItsNewId()
        {
            Start(new InputDevicesRecorderModule());
            var id = ReportNativeDevice(Hmd);
            InputSystem.Update();

            ReportNativeDeviceRemoved(id);
            InputSystem.Update();
            var newId = ReportNativeDevice(Hmd);
            InputSystem.Update();

            var devices = Recorded<InputDeviceSample>();
            Assert.That(devices.Select(d => (d.Id, d.Connected)).Distinct(),
                Is.EqualTo(new[] { ((uint)id, true), ((uint)id, false), ((uint)newId, true) }));
        }

        [Test]
        public void BoundControls_AreRecordedWithTheirBindingAndDevice_WhenTheyChange_AndAtKeyframes()
        {
            var gamepad = InputSystem.AddDevice<Gamepad>();
            var mouse = InputSystem.AddDevice<Mouse>();
            var map = new InputActionMap("Player");
            var look = map.AddAction("Look");
            look.AddBinding("<Gamepad>/leftStick");
            look.AddBinding("<Mouse>/delta");
            map.Enable();
            try
            {
                Start(new InputActionsRecorderModule());
                look.ApplyBindingOverride(0, "<Gamepad>/rightStick");
                var otherGamepad = InputSystem.AddDevice<Gamepad>();
                Keyframe();

                var controls = Recorded<InputActionControls>();
                Assert.That(controls.Select(c => c.Action), Is.All.EqualTo("Player/Look"));
                Assert.That(controls.Select(Describe), Is.EqualTo(new[]
                {
                    $"0 /Gamepad/leftStick {gamepad.deviceId}, 1 /Mouse/delta {mouse.deviceId}",
                    $"0 /Gamepad/rightStick {gamepad.deviceId}, 1 /Mouse/delta {mouse.deviceId}",
                    $"0 /Gamepad/rightStick {gamepad.deviceId}, 0 /Gamepad1/rightStick {otherGamepad.deviceId}, " +
                    $"1 /Mouse/delta {mouse.deviceId}",
                    $"0 /Gamepad/rightStick {gamepad.deviceId}, 0 /Gamepad1/rightStick {otherGamepad.deviceId}, " +
                    $"1 /Mouse/delta {mouse.deviceId}"
                }));
                Assert.That(controls.SelectMany(c => c.Controls).Select(c => (c.Space, c.Part)),
                    Is.All.EqualTo((ControlSpace.Unknown, "")));
            }
            finally
            {
                map.Disable();
            }
        }

        [Test]
        public void ControlsOfACompositePart_AreRecordedWithThePartAndItsBinding()
        {
            var gamepad = InputSystem.AddDevice<Gamepad>();
            var zoom = new UnityEngine.InputSystem.InputAction("Zoom");
            zoom.AddCompositeBinding("1DAxis")
                .With("Negative", "<Gamepad>/leftTrigger")
                .With("Positive", "<Gamepad>/rightTrigger");
            zoom.Enable();
            try
            {
                Start(new InputActionsRecorderModule());

                var controls = Recorded<InputActionControls>().Single();
                Assert.That(controls.Action, Is.EqualTo("Zoom"));
                Assert.That(controls.Controls.Select(c => (c.BindingIndex, c.Part, c.Path, c.Device)), Is.EqualTo(new[]
                {
                    (1u, "Negative", "/Gamepad/leftTrigger", (uint)gamepad.deviceId),
                    (2u, "Positive", "/Gamepad/rightTrigger", (uint)gamepad.deviceId)
                }));
            }
            finally
            {
                zoom.Disable();
            }
        }

        [Test]
        public void PositionOfADeviceReportedByTheXRRuntime_IsInTheTrackingSpace()
        {
            ReportNativeDevice(Hmd);
            InputSystem.Update();
            var native = InputSystem.devices.Single(d => d.native);
            var scriptCreated = InputSystem.AddDevice(Hmd);

            Assert.That(InputActionsRecorderModule.GetSpace(native["centerEyePosition"]),
                Is.EqualTo(ControlSpace.Tracking));
            Assert.That(InputActionsRecorderModule.GetSpace(native["isTracked"]), Is.EqualTo(ControlSpace.Unknown));
            Assert.That(InputActionsRecorderModule.GetSpace(scriptCreated["centerEyePosition"]),
                Is.EqualTo(ControlSpace.Unknown));
        }

        // The fixture's runtime stands for the native one: the devices it reports are native, as the XR runtime's.
        private int ReportNativeDevice(InputDeviceDescription description) => (int)CallRuntime("ReportNewInputDevice",
            new[] { typeof(string), typeof(int) }, description.ToJson(),
            UnityEngine.InputSystem.InputDevice.InvalidDeviceId);

        private void ReportNativeDeviceRemoved(int deviceId) =>
            CallRuntime("ReportInputDeviceRemoved", new[] { typeof(int) }, deviceId);

        // Internal to the Input System's test framework.
        private object CallRuntime(string method, Type[] parameters, params object[] arguments)
        {
            var runtime = typeof(InputTestFixture)
                .GetProperty("runtime", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(this);
            return runtime.GetType().GetMethod(method, parameters).Invoke(runtime, arguments);
        }

        private void Start(IRecorderModule module)
        {
            _modules.Add(module);
            _ctx = new RecorderContext(_modules.AsReadOnly(), new SafeRefProvider(), new InMemorySettingsProvider());
            _record = new Record(new Clock(), new RecordMetadata("input", "", DateTime.UtcNow), Allocator.Persistent);
            _ctx.CurrentRecord = _record;
            module.Create(_ctx);
            _ctx.Status = RecorderStatus.Recording;
            module.StartRecording(_ctx);
        }

        private void Keyframe()
        {
            foreach (var module in _modules.OfType<IFrameDataRecorderModule>())
                module.EnqueueFrameData(new FrameInfo(0, 1, true), _ctx);
        }

        private List<T> Recorded<T>() where T : IMessage<T>, new() => _record.TakeTimestampedSamples()
            .Where(s => s.Payload.Is(new T().Descriptor))
            .Select(s => s.Payload.Unpack<T>())
            .ToList();

        private static string Describe(InputActionControls controls) => string.Join(", ",
            controls.Controls.Select(c => $"{c.BindingIndex} {c.Path} {c.Device}"));
    }
}
#endif
