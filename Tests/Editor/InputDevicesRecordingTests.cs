#if INPUT_SYSTEM_ENABLED
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Google.Protobuf;
using NUnit.Framework;
using PLUME.Base.Module.Unity.Input;
using PLUME.Core.Object.SafeRef;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module;
using PLUME.Core.Recorder.Writer;
using PLUME.Core.Settings;
using PLUME.Sample;
using PLUME.Sample.Unity;
using PLUME.Sample.Unity.Settings;
using Unity.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Layouts;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.Utilities;
using InputActionSample = PLUME.Sample.Unity.InputAction;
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

        // An eye tracker, as an XR device holding a position.
        private static readonly InputDeviceDescription Eyes = new()
        {
            interfaceName = "XRInputV1",
            product = "Test Eyes",
            manufacturer = "PLUME",
            capabilities = "{\"deviceName\":\"Test Eyes\",\"manufacturer\":\"PLUME\",\"characteristics\":32," +
                           "\"deviceId\":2,\"inputFeatures\":[{\"name\":\"CenterEyePosition\"," +
                           "\"usageHints\":[],\"featureType\":5,\"customSize\":0}]}"
        };

        private RecorderContext _ctx;
        private FrameStepperHarness _frames;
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

                _frames.Dispose();
                _ctx = null;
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
            _frames.RunFrame(keyframe: true);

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
                _frames.RunFrame(keyframe: true);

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

        [Test]
        public void GazeReportedAgainBeforeRendering_HasTheTimeOfItsDeviceUpdate_ANewUpdateANewTime()
        {
            InputSystem.RegisterBindingComposite<FirstPartComposite>("FirstPart");
            var eyes = InputSystem.AddDevice(Eyes);
            var head = InputSystem.AddDevice(Hmd);
            var gaze = new UnityEngine.InputSystem.InputAction("Gaze",
                UnityEngine.InputSystem.InputActionType.Value);
            gaze.AddCompositeBinding("FirstPart")
                .With("first", eyes.path + "/centerEyePosition")
                .With("second", head.path + "/centerEyePosition");
            gaze.Enable();
            try
            {
                Start(new InputActionsRecorderModule());
                var time = currentTime;

                Move(eyes, Vector3.right, time + 0.001, InputUpdateType.Dynamic);
                // The head's update before rendering: the composite reads the eyes again.
                Move(head, Vector3.up, time + 0.003, InputUpdateType.BeforeRender);
                Move(eyes, Vector3.left, time + 0.009, InputUpdateType.Dynamic);
                // The eyes held still: their update changes no state, triggers nothing.
                Move(eyes, Vector3.left, time + 0.014, InputUpdateType.Dynamic);
                Move(head, Vector3.down, time + 0.015, InputUpdateType.BeforeRender);

                var samples = _frames.Record.TakeTimestampedSamples()
                    .Where(s => s.Payload.Is(InputActionSample.Descriptor))
                    .Select(s => (s.Timestamp, Sample: s.Payload.Unpack<InputActionSample>()))
                    .Where(s => s.Sample.Phase == PLUME.Sample.Unity.InputActionPhase.Performed)
                    .ToList();
                var deviceTimes = samples.Select(s => s.Timestamp - s.Sample.DeviceUpdateAge).ToList();

                Assert.That(samples.Select(s => s.Sample.Vector3.X), Is.EqualTo(new[] { 1f, 1f, -1f, -1f }));
                Assert.That(samples.Select(s => s.Sample.DeviceUpdateAge > 0),
                    Is.EqualTo(new[] { false, true, false, true }));
                Assert.That(deviceTimes[1], Is.EqualTo(deviceTimes[0]), "a re-report: the same update");
                Assert.That(deviceTimes[2], Is.GreaterThan(deviceTimes[1]));
                Assert.That(deviceTimes[3], Is.GreaterThan(deviceTimes[2]), "a new update, of the same state");
            }
            finally
            {
                gaze.Disable();
            }
        }

        // As the XR Interaction Toolkit's fallback composites, which read their first part bound to a control.
        private class FirstPartComposite : InputBindingComposite<Vector3>
        {
            [InputControl(layout = "Vector3")] public int first;
            [InputControl(layout = "Vector3")] public int second;

            public override Vector3 ReadValue(ref InputBindingCompositeContext context) =>
                context.ReadValue<Vector3, Vector3MagnitudeComparer>(first);
        }

        private void Move(UnityEngine.InputSystem.InputDevice device, Vector3 position, double time,
            InputUpdateType update)
        {
            InputSystem.QueueDeltaStateEvent(device["centerEyePosition"], position, time);
            // The record's clock stands still here: the Input System's, a little ahead at each update, stands for the
            // clocks drifting apart, the recorder measuring their offset again before each update.
            currentTime += 0.0001;
            CallRuntime("Update", new[] { typeof(InputUpdateType) }, update);
        }

        [Test]
        public void HapticImpulse_IsRecordedWhenSent_OtherCommandsAreNot()
        {
            var gamepad = InputSystem.AddDevice<Gamepad>();
            Start(new HapticsRecorderModule());

            var impulse = UnityEngine.InputSystem.XR.Haptics.SendHapticImpulseCommand.Create(1, 0.5f, 0.25f);
            gamepad.ExecuteCommand(ref impulse);
            gamepad.SetMotorSpeeds(0.1f, 0.2f);

            var sample = Recorded<HapticImpulse>().Single();
            Assert.That((sample.Device, sample.Channel, sample.Amplitude, sample.Duration),
                Is.EqualTo(((uint)gamepad.deviceId, 1u, 0.5f, 0.25f)));
        }

        [Test]
        public void InputSystemSettings_AreRecordedAtTheStartAndAtKeyframes()
        {
            Start(new InputSystemSettingsRecorderModule());
            InputSystem.settings.updateMode = InputSettings.UpdateMode.ProcessEventsManually;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            _frames.RunFrame(keyframe: true);

            var settings = Recorded<InputSystemSettingsUpdate>();
            Assert.That((settings[0].UpdateMode, settings[0].BackgroundBehavior),
                Is.EqualTo((InputUpdateMode.DynamicUpdate,
                    InputBackgroundBehavior.ResetAndDisableNonBackgroundDevices)));
            Assert.That(settings[0].PollingFrequency, Is.EqualTo(InputSystem.pollingFrequency));
            Assert.That((settings[^1].UpdateMode, settings[^1].BackgroundBehavior),
                Is.EqualTo((InputUpdateMode.Manual, InputBackgroundBehavior.IgnoreFocus)));
        }

        [Test]
        public void ActionSamples_ReferToADescriptionDeclaredOnce_AgainWhenRebound()
        {
            var gamepad = InputSystem.AddDevice<Gamepad>();
            var map = new InputActionMap("Player");
            var fire = map.AddAction("Fire", UnityEngine.InputSystem.InputActionType.Button, "<Gamepad>/buttonSouth");
            map.Enable();
            try
            {
                Start(new InputActionsRecorderModule());
                Press(gamepad.buttonSouth);
                Release(gamepad.buttonSouth);
                fire.ApplyBindingOverride("<Gamepad>/buttonEast");
                Press(gamepad.buttonEast);

                using var declarations = new DataChunks(Allocator.Temp);
                using var timeless = new DataChunks(Allocator.Temp);
                using var timestamped = new DataChunksTimestamped(Allocator.Temp);
                _frames.Record.RemoveSamplesToWrite(declarations, timeless, timestamped, null);
                using var declared = new MemoryStream(declarations.GetDataSpan().ToArray());
                var descriptions = new List<InputActionDescription>();
                while (declared.Position < declared.Length)
                    descriptions.Add(PackedSample.Parser.ParseDelimitedFrom(declared).Payload
                        .Unpack<InputActionDescription>());
                using var recorded = new MemoryStream(timestamped.GetDataSpan(0, timestamped.ChunksCount).ToArray());
                var actions = RecordReader.ReadSamples(recorded).Where(s => s.Payload.Is(InputActionSample.Descriptor))
                    .Select(s => s.Payload.Unpack<InputActionSample>()).ToList();

                Assert.That(descriptions.Select(d => (d.Id, d.Name, string.Join(";", d.BindingPaths), d.Type)),
                    Is.EqualTo(new[]
                    {
                        (1u, "Player/Fire", "<Gamepad>/buttonSouth", PLUME.Sample.Unity.InputActionType.Button),
                        (2u, "Player/Fire", "<Gamepad>/buttonEast", PLUME.Sample.Unity.InputActionType.Button)
                    }));
                Assert.That(actions.Select(a => a.Action).Distinct(), Is.EqualTo(new[] { 1u, 2u }));
                Assert.That(actions.Select(a => a.Name + string.Join(";", a.BindingPaths)), Is.All.Empty);
            }
            finally
            {
                map.Disable();
            }
        }

        [Test]
        public void RawValues_ReferToTheLayoutOfTheirType_RecordedOnce()
        {
            InputSystem.AddDevice<Touchscreen>();
            var touch = new UnityEngine.InputSystem.InputAction("Touch",
                UnityEngine.InputSystem.InputActionType.PassThrough, "<Touchscreen>/primaryTouch");
            touch.Enable();
            try
            {
                Start(new InputActionsRecorderModule());
                BeginTouch(1, new UnityEngine.Vector2(10, 20));
                EndTouch(1, new UnityEngine.Vector2(10, 20));

                using var declarations = new DataChunks(Allocator.Temp);
                using var timeless = new DataChunks(Allocator.Temp);
                using var timestamped = new DataChunksTimestamped(Allocator.Temp);
                _frames.Record.RemoveSamplesToWrite(declarations, timeless, timestamped, null);
                using var timelessStream = new MemoryStream(timeless.GetDataSpan().ToArray());
                var layouts = new List<RawValueLayout>();
                while (timelessStream.Position < timelessStream.Length)
                {
                    var payload = PackedSample.Parser.ParseDelimitedFrom(timelessStream).Payload;
                    if (payload.Is(RawValueLayout.Descriptor))
                        layouts.Add(payload.Unpack<RawValueLayout>());
                }

                using var recorded = new MemoryStream(timestamped.GetDataSpan(0, timestamped.ChunksCount).ToArray());
                var raws = RecordReader.ReadSamples(recorded).Where(s => s.Payload.Is(InputActionSample.Descriptor))
                    .Select(s => s.Payload.Unpack<InputActionSample>().Raw).Where(raw => raw != null).ToList();

                var layout = layouts.Single();
                Assert.That((layout.Id, layout.Type), Is.EqualTo((1u, typeof(TouchState).FullName)));
                Assert.That(raws, Is.Not.Empty);
                Assert.That(raws.Select(raw => (raw.Layout, raw.Type, raw.Data.Length)),
                    Is.All.EqualTo((1u, "", (int)layout.Size)));
            }
            finally
            {
                touch.Disable();
            }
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
            _frames = new FrameStepperHarness(_ctx);
            module.Create(_ctx);
            _ctx.Status = RecorderStatus.Recording;
            module.StartRecording(_ctx);
        }

        private List<T> Recorded<T>() where T : IMessage<T>, new() => _frames.Record.TakeTimestampedSamples()
            .Where(s => s.Payload.Is(new T().Descriptor))
            .Select(s => s.Payload.Unpack<T>())
            .ToList();

        private static string Describe(InputActionControls controls) => string.Join(", ",
            controls.Controls.Select(c => $"{c.BindingIndex} {c.Path} {c.Device}"));
    }
}
#endif
