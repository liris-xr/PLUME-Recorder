#if INPUT_SYSTEM_ENABLED
using System;
using System.Collections.Generic;
using PLUME.Core;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Sample.Unity;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.Layouts;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Scripting;
using InputDevice = UnityEngine.InputSystem.InputDevice;
using InputDeviceSample = PLUME.Sample.Unity.InputDevice;

namespace PLUME.Base.Module.Unity.Input
{
    /// <summary>
    /// Records the devices of the Input System: those connected when the recording starts, each one added, removed,
    /// reconnected or whose usages change, and every connected device again at each keyframe. Also records whether the
    /// XR runtime tracks the pose of its devices, at each change.
    /// </summary>
    [Preserve]
    public class InputDevicesRecorderModule : FrameDataRecorderModule<NoFrameData>, IInputStateChangeMonitor
    {
        // The interface of the devices Unity's XR input reports, as XRUtilities.InterfaceMatchAnyVersion matches it.
        private const string XRInputInterfacePrefix = "XRInput";

        // The layouts of the devices that the XR runtime reports: those of Unity's XR input, and the base layout of the
        // OpenXR plugin's devices (e.g. the eye gaze).
        private static readonly string[] XRLayouts = { "XRHMD", "XRController", "OpenXRDevice" };

        // UnityEngine.XR.InputTrackingState flags.
        private const int PositionTracked = 1;
        private const int RotationTracked = 2;

        private RecorderContext _ctx;

        // The tracking state control of each device of the XR runtime that has one, monitored for changes.
        private readonly Dictionary<InputDevice, IntegerControl> _trackingStates = new();

        protected override void OnCreate(RecorderContext ctx)
        {
            base.OnCreate(ctx);
            Subscribe<Action<InputDevice, InputDeviceChange>>(
                h => InputSystem.onDeviceChange += h,
                h => InputSystem.onDeviceChange -= h,
                (device, change) => OnDeviceChange(device, change, ctx));
        }

        protected override void OnStartRecording(RecorderContext ctx)
        {
            base.OnStartRecording(ctx);
            _ctx = ctx;
            foreach (var device in InputSystem.devices)
            {
                ctx.CurrentRecord.RecordTimestampedManagedSample(CreateSample(device, true));
                TrackPose(device);
            }
        }

        protected override void OnStopRecording(RecorderContext ctx)
        {
            base.OnStopRecording(ctx);
            foreach (var pair in _trackingStates)
            {
                if (pair.Key.added)
                    InputState.RemoveChangeMonitor(pair.Value, this);
            }

            _trackingStates.Clear();
        }

        protected override void OnKeyframe(RecorderContext ctx)
        {
            base.OnKeyframe(ctx);
            foreach (var device in InputSystem.devices)
                ctx.CurrentRecord.RecordTimestampedManagedSample(CreateSample(device, true));
            foreach (var trackingState in _trackingStates.Values)
                RecordTrackingState(trackingState, ctx.CurrentRecord.Time);
        }

        protected override NoFrameData CollectFrameData(FrameInfo frameInfo, RecorderContext ctx) => null;

        // Called by the Input System: an exception escaping it would skip the application's own callbacks.
        private void OnDeviceChange(InputDevice device, InputDeviceChange change, RecorderContext ctx)
        {
            if (!ctx.IsRecordingWith(this))
                return;

            try
            {
                switch (change)
                {
                    case InputDeviceChange.Added:
                    case InputDeviceChange.Reconnected:
                    case InputDeviceChange.UsageChanged:
                        ctx.CurrentRecord.RecordTimestampedManagedSample(CreateSample(device, true));
                        TrackPose(device);
                        break;
                    // The Input System removes the change monitors of a removed device.
                    case InputDeviceChange.Removed:
                        ctx.CurrentRecord.RecordTimestampedManagedSample(CreateSample(device, false));
                        _trackingStates.Remove(device);
                        break;
                }
            }
            catch (Exception e)
            {
                ErrorReporter.Report($"{nameof(InputDevicesRecorderModule)}.{nameof(OnDeviceChange)}",
                    "Failed to record an input device change. That change is missing from the record.", e);
            }
        }

        // The tracking state of the device ("trackingState", e.g. of an HMD) or else of its pose ("pose/trackingState",
        // e.g. of the eye gaze).
        private void TrackPose(InputDevice device)
        {
            if (_trackingStates.ContainsKey(device) || !IsXRRuntimeDevice(device))
                return;

            if ((device.TryGetChildControl("trackingState") ?? device.TryGetChildControl("pose/trackingState")) is not
                IntegerControl trackingState)
                return;

            _trackingStates.Add(device, trackingState);
            InputState.AddChangeMonitor(trackingState, this);
            RecordTrackingState(trackingState, _ctx.CurrentRecord.Time);
        }

        // Called by the Input System when the input event changing a tracking state is processed.
        void IInputStateChangeMonitor.NotifyControlStateChanged(InputControl control, double time,
            InputEventPtr eventPtr, long monitorIndex)
        {
            if (!_ctx.IsRecordingWith(this))
                return;

            try
            {
                var inputClockOffset = _ctx.CurrentRecord.Time / 1e9 - InputState.currentTime;
                RecordTrackingState((IntegerControl)control,
                    InputActionsRecorderModule.ToRecordTime(time, inputClockOffset));
            }
            catch (Exception e)
            {
                ErrorReporter.Report($"{nameof(InputDevicesRecorderModule)}.{nameof(RecordTrackingState)}",
                    "Failed to record a tracking state change. That change is missing from the record.", e);
            }
        }

        void IInputStateChangeMonitor.NotifyTimerExpired(InputControl control, double time, long monitorIndex,
            int timerIndex)
        {
        }

        private void RecordTrackingState(IntegerControl trackingState, ulong time)
        {
            var flags = trackingState.ReadValue();
            _ctx.CurrentRecord.RecordTimestampedManagedSample(new InputDeviceTrackingState
            {
                Device = (uint)trackingState.device.deviceId,
                Position = (flags & PositionTracked) != 0,
                Rotation = (flags & RotationTracked) != 0
            }, time);
        }

        internal static InputDeviceSample CreateSample(InputDevice device, bool connected)
        {
            var description = device.description;
            var sample = new InputDeviceSample
            {
                Id = (uint)device.deviceId,
                Connected = connected,
                Layout = device.layout,
                Native = device.native,
                // Never the serial number, nor the capabilities that hold it for XR devices.
                InterfaceName = description.interfaceName ?? "",
                Product = description.product ?? "",
                Manufacturer = description.manufacturer ?? "",
                Version = description.version ?? ""
            };

            for (var layout = InputSystem.GetNameOfBaseLayout(device.layout);
                 !string.IsNullOrEmpty(layout);
                 layout = InputSystem.GetNameOfBaseLayout(layout))
                sample.BaseLayouts.Add(layout);

            foreach (var usage in device.usages)
                sample.Usages.Add(usage.ToString());

            if (IsXRInput(description) && !string.IsNullOrEmpty(description.capabilities))
            {
                var characteristics = JsonUtility.FromJson<XRDeviceCapabilities>(description.capabilities)
                    .characteristics;
                for (var flag = 1u; flag != 0 && flag <= characteristics; flag <<= 1)
                {
                    if ((characteristics & flag) != 0)
                        sample.XrCharacteristics.Add((XRDeviceCharacteristic)flag);
                }
            }

            return sample;
        }

        /// <summary>
        /// Whether the XR runtime reported the device: it is native, and its layout is based on an XR one. Unity gives
        /// the poses of such a device in the tracking space.
        /// </summary>
        internal static bool IsXRRuntimeDevice(InputDevice device)
        {
            if (!device.native)
                return false;

            foreach (var layout in XRLayouts)
            {
                if (InputSystem.IsFirstLayoutBasedOnSecond(device.layout, layout))
                    return true;
            }

            return false;
        }

        private static bool IsXRInput(InputDeviceDescription description) =>
            description.interfaceName != null &&
            description.interfaceName.StartsWith(XRInputInterfacePrefix, StringComparison.Ordinal);

        // The characteristics of the XR device descriptor (UnityEngine.InputSystem.XR.XRDeviceDescriptor) that the
        // capabilities of an XR input device hold.
        [Serializable]
        private struct XRDeviceCapabilities
        {
            public uint characteristics;
        }
    }
}
#endif
