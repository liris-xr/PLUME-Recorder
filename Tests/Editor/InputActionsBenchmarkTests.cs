#if INPUT_SYSTEM_ENABLED
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using PLUME.Base.Module.Unity.Input;
using PLUME.Core.Object.SafeRef;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module;
using PLUME.Core.Settings;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Layouts;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.Utilities;
using Debug = UnityEngine.Debug;
using InputActionSample = PLUME.Sample.Unity.InputAction;

namespace Tests.Editor
{
    /// <summary>
    /// Cost per frame of recording the input actions of an XR application at 90 Hz: about 100 actions as the XR
    /// Interaction Toolkit's, the head and hands updated each frame and before rendering, the eyes at their tracker's
    /// rate and read by fallback composites. Explicit: run on demand.
    /// </summary>
    [TestFixture, Explicit("Benchmark")]
    public class InputActionsBenchmarkTests : InputTestFixture
    {
        private const double FrameRate = 90;
        private const int Frames = 1000;

        [TestCase(120)]
        [TestCase(200)]
        public void XRInteractionToolkitActions(double eyeRate)
        {
            InputSystem.RegisterBindingComposite<FirstPartVector3>("FirstPartVector3");
            InputSystem.RegisterBindingComposite<FirstPartQuaternion>("FirstPartQuaternion");
            var head = InputSystem.AddDevice(XRDevice("Head", "CenterEyePosition:5", "CenterEyeRotation:6"));
            var eyes = InputSystem.AddDevice(XRDevice("Eyes", "CenterEyePosition:5", "CenterEyeRotation:6"));
            var hands = new[] { "Left", "Right" }.Select(hand => InputSystem.AddDevice(XRDevice(hand,
                "DevicePosition:5", "DeviceRotation:6", "Trigger:3", "Grip:3", "PrimaryButton:1"))).ToArray();
            var map = CreateActions(head, eyes, hands);
            map.Enable();

            IRecorderModule module = new InputActionsRecorderModule();
            // Internal to the Input System's test framework, as the updates before rendering.
            var runtime = typeof(InputTestFixture)
                .GetProperty("runtime", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(this);
            var update = (Action<InputUpdateType>)Delegate.CreateDelegate(typeof(Action<InputUpdateType>), runtime,
                "Update");
            var ctx = new RecorderContext(new List<IRecorderModule> { module }.AsReadOnly(), new SafeRefProvider(),
                new InMemorySettingsProvider());
            var frames = new FrameStepperHarness(ctx);
            var frame = 0;
            var eyeUpdates = 0.0;

            // Head and hands updated at each frame's start and before rendering; the eyes at their own rate.
            void RunFrame()
            {
                var time = currentTime + frame++ / FrameRate;
                var angle = frame * 0.01f;
                Move(head, "centerEye", angle, time);
                foreach (var hand in hands)
                    Move(hand, "device", angle, time);
                for (eyeUpdates += eyeRate / FrameRate; eyeUpdates >= 1; eyeUpdates--)
                    Move(eyes, "centerEye", angle + (float)eyeUpdates, time);
                update(InputUpdateType.Dynamic);

                Move(head, "centerEye", angle + 0.005f, time + 0.0015);
                foreach (var hand in hands)
                    Move(hand, "device", angle + 0.005f, time + 0.0015);
                update(InputUpdateType.BeforeRender);
            }

            try
            {
                var idleMs = Measure(RunFrame);

                module.Create(ctx);
                ctx.Status = RecorderStatus.Recording;
                module.StartRecording(ctx);
                frames.Record.TakeTimestampedSamples();
                var recordingMs = Measure(RunFrame);

                var samples = frames.Record.TakeTimestampedSamples()
                    .Where(s => s.Payload.Is(InputActionSample.Descriptor))
                    .Select(s => s.Payload.Unpack<InputActionSample>())
                    .ToList();
                var gaze = samples.Where(s => s.Name == "XRI/Eye Gaze Position").ToList();
                Debug.Log($"{map.actions.Count} actions, eyes at {eyeRate} Hz: " +
                          $"{recordingMs - idleMs:0.000} ms/frame to record ({idleMs:0.000} without), " +
                          $"{samples.Count / (double)Frames:0.0} samples/frame; " +
                          $"eye gaze position: {gaze.Count / (double)Frames:0.00} samples/frame, " +
                          $"{gaze.Sum(s => s.CalculateSize()) * FrameRate * 60 / Frames / 1024:0.0} KiB/min of " +
                          "payloads");
            }
            finally
            {
                if (ctx.Status == RecorderStatus.Recording)
                {
                    ctx.Status = RecorderStatus.Stopped;
                    module.StopRecording(ctx);
                    module.Destroy(ctx);
                }

                map.Disable();
                frames.Dispose();
            }
        }

        // Milliseconds per frame.
        private static double Measure(Action runFrame)
        {
            for (var i = 0; i < 50; i++)
                runFrame();

            var stopwatch = Stopwatch.StartNew();
            for (var i = 0; i < Frames; i++)
                runFrame();
            return stopwatch.Elapsed.TotalMilliseconds / Frames;
        }

        // About 100 actions, as the XR Interaction Toolkit's: poses changing every update, buttons and axes idle.
        private static InputActionMap CreateActions(UnityEngine.InputSystem.InputDevice head,
            UnityEngine.InputSystem.InputDevice eyes, UnityEngine.InputSystem.InputDevice[] hands)
        {
            var map = new InputActionMap("XRI");
            map.AddAction("Eye Gaze Position", UnityEngine.InputSystem.InputActionType.Value)
                .AddCompositeBinding("FirstPartVector3")
                .With("first", eyes.path + "/centerEyePosition")
                .With("second", head.path + "/centerEyePosition");
            map.AddAction("Eye Gaze Rotation", UnityEngine.InputSystem.InputActionType.Value)
                .AddCompositeBinding("FirstPartQuaternion")
                .With("first", eyes.path + "/centerEyeRotation")
                .With("second", head.path + "/centerEyeRotation");
            map.AddAction("Head Position", binding: head.path + "/centerEyePosition");
            map.AddAction("Head Rotation", binding: head.path + "/centerEyeRotation");

            foreach (var hand in hands)
            {
                foreach (var pose in new[] { "", "Aim ", "Poke ", "Pinch " })
                {
                    map.AddAction($"{hand.name} {pose}Position", binding: hand.path + "/devicePosition");
                    map.AddAction($"{hand.name} {pose}Rotation", binding: hand.path + "/deviceRotation");
                }

                for (var i = 0; map.actions.Count < (hand == hands[0] ? 54 : 100); i++)
                {
                    var control = new[] { "trigger", "grip", "primaryButton" }[i % 3];
                    map.AddAction($"{hand.name} Input {i}",
                        control == "primaryButton"
                            ? UnityEngine.InputSystem.InputActionType.Button
                            : UnityEngine.InputSystem.InputActionType.Value,
                        hand.path + "/" + control);
                }
            }

            return map;
        }

        private static InputDeviceDescription XRDevice(string name, params string[] features) => new()
        {
            interfaceName = "XRInputV1",
            product = name,
            manufacturer = "PLUME",
            capabilities = $"{{\"deviceName\":\"{name}\",\"manufacturer\":\"PLUME\",\"characteristics\":32," +
                           "\"inputFeatures\":[" + string.Join(",", features.Select(feature =>
                           {
                               var parts = feature.Split(':');
                               return $"{{\"name\":\"{parts[0]}\",\"usageHints\":[],\"featureType\":{parts[1]}," +
                                      "\"customSize\":0}";
                           })) + "]}"
        };

        private static void Move(UnityEngine.InputSystem.InputDevice device, string prefix, float angle, double time)
        {
            InputSystem.QueueDeltaStateEvent(device[prefix + "Position"], new Vector3(Mathf.Sin(angle), 1, 0), time);
            InputSystem.QueueDeltaStateEvent(device[prefix + "Rotation"], Quaternion.Euler(0, angle, 0), time);
        }

        // As the XR Interaction Toolkit's fallback composites, which read their first part bound to a control.
        private class FirstPartVector3 : InputBindingComposite<Vector3>
        {
            [InputControl(layout = "Vector3")] public int first;
            [InputControl(layout = "Vector3")] public int second;

            public override Vector3 ReadValue(ref InputBindingCompositeContext context) =>
                context.ReadValue<Vector3, Vector3MagnitudeComparer>(first);
        }

        private class FirstPartQuaternion : InputBindingComposite<Quaternion>
        {
            [InputControl(layout = "Quaternion")] public int first;
            [InputControl(layout = "Quaternion")] public int second;

            public override Quaternion ReadValue(ref InputBindingCompositeContext context) =>
                context.ReadValue<Quaternion, QuaternionMagnitudeComparer>(first);
        }

        private struct QuaternionMagnitudeComparer : IComparer<Quaternion>
        {
            public int Compare(Quaternion x, Quaternion y) => 0;
        }
    }
}
#endif
