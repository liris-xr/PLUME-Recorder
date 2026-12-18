#if INPUT_SYSTEM_ENABLED
using System;
using PLUME.Core;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Sample.Unity;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.Utilities;
using UnityEngine.Scripting;
using InputDevice = UnityEngine.InputSystem.InputDevice;

namespace PLUME.Base.Module.Unity.Input
{
    /// <summary>
    /// Records the haptic impulses that the application sends to the devices of the Input System, as
    /// <c>SendHapticImpulseCommand</c>s (e.g. <c>XRControllerWithRumble.SendImpulse</c>, or the XR Interaction
    /// Toolkit's haptics on a device that is not an OpenXR one), when sent.
    /// </summary>
    /// <remarks>
    /// Not the impulses of the OpenXR plugin's haptic actions (<c>OpenXRInput.SendHapticImpulse</c>): they go straight
    /// to the runtime, with no event.
    /// </remarks>
    [Preserve]
    public class HapticsRecorderModule : FrameDataRecorderModule<NoFrameData>
    {
        // SendHapticImpulseCommand's type, which it keeps private.
        private static readonly FourCC HapticImpulseCommand = new('X', 'H', 'I', '0');

        private RecorderContext _ctx;
        private unsafe InputDeviceCommandDelegate _onDeviceCommand;

        protected override unsafe void OnStartRecording(RecorderContext ctx)
        {
            base.OnStartRecording(ctx);
            _ctx = ctx;
            _onDeviceCommand ??= OnDeviceCommand;
            InputSystem.onDeviceCommand += _onDeviceCommand;
        }

        protected override void OnStopRecording(RecorderContext ctx)
        {
            base.OnStopRecording(ctx);
            InputSystem.onDeviceCommand -= _onDeviceCommand;
        }

        protected override NoFrameData CollectFrameData(FrameInfo frameInfo, RecorderContext ctx) => null;

        // Called by the Input System for every command: an exception escaping it would fail the application's command.
        private unsafe long? OnDeviceCommand(InputDevice device, InputDeviceCommand* command)
        {
            if (command->type != HapticImpulseCommand || !_ctx.IsRecordingWith(this))
                return null;

            try
            {
                _ctx.CurrentRecord.RecordTimestampedManagedSample(ToSample(device.deviceId, command));
            }
            catch (Exception e)
            {
                ErrorReporter.Report($"{nameof(HapticsRecorderModule)}.{nameof(OnDeviceCommand)}",
                    "Failed to record a haptic impulse. It is missing from the record.", e);
            }

            // Not handled: the command goes on to the device.
            return null;
        }

        // SendHapticImpulseCommand's payload: the motor channel (int), the amplitude (float) and the duration (float).
        internal static unsafe HapticImpulse ToSample(int deviceId, InputDeviceCommand* command)
        {
            var payload = (byte*)command->payloadPtr;
            return new HapticImpulse
            {
                Device = (uint)deviceId,
                Channel = (uint)*(int*)payload,
                Amplitude = *(float*)(payload + sizeof(int)),
                Duration = *(float*)(payload + sizeof(int) + sizeof(float))
            };
        }
    }
}
#endif
