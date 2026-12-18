#if INPUT_SYSTEM_ENABLED
using System;
using System.Collections.Generic;
using System.Linq;
using Google.Protobuf;
using PLUME.Core;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Core.Utils;
using PLUME.Sample.Unity;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Scripting;
using InputAction = UnityEngine.InputSystem.InputAction;
using InputActionPhase = UnityEngine.InputSystem.InputActionPhase;
using InputActionType = UnityEngine.InputSystem.InputActionType;
using InputDevice = UnityEngine.InputSystem.InputDevice;
using Logger = PLUME.Core.Logger;

namespace PLUME.Base.Module.Unity.Input
{
    /// <summary>
    /// Records the input actions when they are triggered, and the controls each one is bound to: when it starts being
    /// recorded, when they change and at each keyframe. Each action is described once, by a declaration that its
    /// samples refer to by id, and again when its name, bindings or type change.
    /// </summary>
    [Preserve]
    public class InputActionsRecorderModule : FrameDataRecorderModule<NoFrameData>
    {
        private RecorderContext _ctx;
        private readonly HashSet<InputAction> _subscribedActions = new();

        // The id of each raw value type's layout, recorded before its first value.
        private readonly Dictionary<Type, uint> _layoutIds = new();

        // The description each action's samples refer to, as last declared.
        private readonly Dictionary<InputAction, InputActionDescription> _descriptions = new();
        private uint _lastDescriptionId;

        // Record time minus Input System time, in seconds. Measured before each input update rather than per callback,
        // so that the callbacks of one event (e.g. started and performed) get the same timestamp, and kept close to the
        // clocks' drift. Null until the first update of the recording, as the record clock starts after the modules.
        private double? _inputClockOffset;

        // For each action with a composite whose parts are on several devices: the device its value is read from (the
        // composite's first bound part) by the control of another device that triggers it.
        private readonly Dictionary<InputAction, Dictionary<InputControl, InputDevice>> _valueDevices = new();

        // The last update time of each device that a sample reported, and the record time it was recorded at: a
        // sample reporting the same update again reports the same record time, though the clocks' offset changes.
        private readonly Dictionary<InputDevice, (double InputTime, ulong RecordTime)> _deviceUpdateTimes = new();

        // One callback per phase: the phase is wiped from the action's state when it is reset (see IsReset).
        private readonly Action<InputAction.CallbackContext> _onStarted;
        private readonly Action<InputAction.CallbackContext> _onPerformed;
        private readonly Action<InputAction.CallbackContext> _onCanceled;

        public InputActionsRecorderModule()
        {
            _onStarted = context => OnActionTriggered(context, Sample.Unity.InputActionPhase.Started);
            _onPerformed = context => OnActionTriggered(context, Sample.Unity.InputActionPhase.Performed);
            _onCanceled = context => OnActionTriggered(context, Sample.Unity.InputActionPhase.Canceled);
        }

        protected override void OnStartRecording(RecorderContext ctx)
        {
            base.OnStartRecording(ctx);
            _ctx = ctx;

            _inputClockOffset = null;
            InputSystem.onBeforeUpdate += OnBeforeInputUpdate;

            var enabledActions = InputSystem.ListEnabledActions();

            foreach (var action in enabledActions)
                Subscribe(action);

            // Actions enabled later (e.g. by a component enabled during the recording) are recorded from then on.
            InputSystem.onActionChange += OnActionChange;

            if (enabledActions.Count == 0)
            {
                Logger.LogWarning("No enabled input action found yet: input actions are recorded once enabled.");
            }
            else
            {
                var actionMapNames = enabledActions
                    .Where(a => a.actionMap != null)
                    .Select(a => a.actionMap.asset == null
                        ? a.actionMap.name
                        : a.actionMap.asset.name + '/' + a.actionMap.name)
                    .Distinct()
                    .OrderBy(name => name)
                    .ToList();

                if (actionMapNames.Count == 0)
                    Logger.Log("Recording input actions from no action map (standalone actions only).");
                else
                    Logger.Log(
                        $"Recording {actionMapNames.Count} input action map(s): {string.Join(", ", actionMapNames)}");

                var actionNames = enabledActions.Select(GetActionName).OrderBy(name => name);
                Logger.Log($"Recording {enabledActions.Count} input action(s): {string.Join(", ", actionNames)}");
            }
        }

        protected override void OnStopRecording(RecorderContext ctx)
        {
            base.OnStopRecording(ctx);
            InputSystem.onBeforeUpdate -= OnBeforeInputUpdate;
            InputSystem.onActionChange -= OnActionChange;

            foreach (var action in _subscribedActions)
            {
                action.started -= _onStarted;
                action.performed -= _onPerformed;
                action.canceled -= _onCanceled;
            }

            _subscribedActions.Clear();
            _layoutIds.Clear();
            _descriptions.Clear();
            _lastDescriptionId = 0;
            _valueDevices.Clear();
            _deviceUpdateTimes.Clear();
        }

        protected override void OnKeyframe(RecorderContext ctx)
        {
            base.OnKeyframe(ctx);
            foreach (var action in _subscribedActions)
                RecordControls(action);
        }

        protected override NoFrameData CollectFrameData(FrameInfo frameInfo, RecorderContext ctx) => null;

        private void Subscribe(InputAction action)
        {
            if (!_subscribedActions.Add(action))
                return;

            action.started += _onStarted;
            action.performed += _onPerformed;
            action.canceled += _onCanceled;
            RecordControls(action);
        }

        // Called by the Input System: an exception escaping it would skip the application's own callbacks.
        private void OnActionChange(object obj, InputActionChange change)
        {
            if (!_ctx.IsRecordingWith(this))
                return;

            try
            {
                switch (change)
                {
                    case InputActionChange.ActionEnabled when obj is InputAction action:
                        Subscribe(action);
                        break;
                    case InputActionChange.ActionMapEnabled when obj is InputActionMap map:
                        foreach (var action in map.actions)
                            Subscribe(action);
                        break;
                    // Sent for an action without map, or for all the actions of a map, or of an asset.
                    case InputActionChange.BoundControlsChanged:
                        foreach (var action in obj as IEnumerable<InputAction> ?? new[] { (InputAction)obj })
                        {
                            if (_subscribedActions.Contains(action))
                                RecordControls(action);
                        }

                        break;
                }
            }
            catch (Exception e)
            {
                ErrorReporter.Report($"{nameof(InputActionsRecorderModule)}.{nameof(OnActionChange)}",
                    "Failed to record a change of the input actions. That change is missing from the record.", e);
            }
        }

        private void RecordControls(InputAction action)
        {
            var sample = new InputActionControls { Action = GetActionName(action) };
            if (_valueDevices.TryGetValue(action, out var valueDevices))
                valueDevices.Clear();
            var composite = -1;
            InputDevice compositeDevice = null;

            foreach (var control in action.controls)
            {
                var bindingIndex = action.GetBindingIndexForControl(control);
                var binding = action.bindings[bindingIndex];

                // The controls follow their bindings' order: a composite's first control is its first bound part's.
                if (binding.isPartOfComposite)
                {
                    var compositeIndex = bindingIndex;
                    while (!action.bindings[compositeIndex].isComposite)
                        compositeIndex--;

                    if (compositeIndex != composite)
                    {
                        composite = compositeIndex;
                        compositeDevice = control.device;
                    }
                    else if (control.device != compositeDevice)
                    {
                        if (valueDevices == null)
                            _valueDevices[action] = valueDevices = new Dictionary<InputControl, InputDevice>();
                        valueDevices[control] = compositeDevice;
                    }
                }

                sample.Controls.Add(new InputActionControl
                {
                    Path = control.path,
                    BindingIndex = (uint)bindingIndex,
                    Device = (uint)control.device.deviceId,
                    Space = GetSpace(control),
                    Part = binding.isPartOfComposite ? binding.name ?? "" : ""
                });
            }

            _ctx.CurrentRecord.RecordTimestampedManagedSample(sample);
        }

        /// <summary>
        /// The tracking space for a position, rotation or pose of a device that the XR runtime reports, as Unity's XR
        /// input gives every pose (e.g. Unity's OpenXR plugin); unknown otherwise, e.g. for a device a script created.
        /// </summary>
        internal static ControlSpace GetSpace(InputControl control)
        {
            var spatial = control.valueType == typeof(Vector3) || control.valueType == typeof(Quaternion) ||
                          control.layout == "Pose";
            return spatial && InputDevicesRecorderModule.IsXRRuntimeDevice(control.device)
                ? ControlSpace.Tracking
                : ControlSpace.Unknown;
        }

        /// <summary>
        /// The name recorded for an action: "Map/Action", or "Action" for an action without map (e.g. those of a
        /// tracked pose driver) or with an unnamed map, as <see cref="InputAction.ToString"/> names them.
        /// </summary>
        internal static string GetActionName(InputAction action)
        {
            var mapName = action.actionMap?.name;
            // Actions created without name have a null one, which the sample rejects.
            return string.IsNullOrEmpty(mapName) ? action.name ?? "" : mapName + '/' + action.name;
        }

        private void OnActionTriggered(InputAction.CallbackContext context, Sample.Unity.InputActionPhase phase)
        {
            if (!_ctx.IsRecordingWith(this))
                return;

            // Called by the Input System: an exception escaping it would skip the application's own callbacks.
            try
            {
                var sample = CreateSample(context, phase, Describe(context.action));

                if (sample.ValueCase == Sample.Unity.InputAction.ValueOneofCase.Raw)
                    sample.Raw.Layout = GetLayoutId(context.valueType);

                ulong timestamp;
                if (IsReset(context))
                {
                    timestamp = _ctx.CurrentRecord.Time;
                }
                else
                {
                    var inputClockOffset = _inputClockOffset ?? MeasureInputClockOffset();
                    timestamp = ToRecordTime(context.time, inputClockOffset);
                    // The device time of an earlier update can only come after the timestamp by the drift of the
                    // clocks' offset, measured again in between.
                    sample.DeviceUpdateAge =
                        timestamp - Math.Min(timestamp, DeviceUpdateTime(context, timestamp, inputClockOffset));
                }

                _ctx.CurrentRecord.RecordTimestampedManagedSample(sample, timestamp);
            }
            catch (Exception e)
            {
                ErrorReporter.Report($"{nameof(InputActionsRecorderModule)}.{nameof(OnActionTriggered)}",
                    "Failed to record an input action. That action is missing from the record.", e);
            }
        }

        /// <summary>
        /// When the device that the action's value is read from was last updated, on the record clock: the timestamp
        /// when it triggered the action, else its last update (e.g. the eye gaze a fallback composite reads first,
        /// reported again as the head, another part, is updated).
        /// </summary>
        private ulong DeviceUpdateTime(InputAction.CallbackContext context, ulong timestamp, double inputClockOffset)
        {
            // shortcut: a composite combining parts of several devices (e.g. a modifier and a button) is told the age
            // of its first part's device; tell which parts it read if a reader needs it.
            var device = context.control.device;
            // The triggering device's last update time is set after the event that triggers the action is processed.
            var inputTime = context.time;
            var triggered = true;
            if (_valueDevices.TryGetValue(context.action, out var valueDevices) &&
                valueDevices.TryGetValue(context.control, out var valueDevice))
            {
                device = valueDevice;
                inputTime = valueDevice.lastUpdateTime;
                triggered = false;
            }

            if (_deviceUpdateTimes.TryGetValue(device, out var recorded) && recorded.InputTime == inputTime)
                return recorded.RecordTime;

            var recordTime = triggered ? timestamp : ToRecordTime(inputTime, inputClockOffset);
            _deviceUpdateTimes[device] = (inputTime, recordTime);
            return recordTime;
        }

        private uint GetLayoutId(Type valueType)
        {
            if (_layoutIds.TryGetValue(valueType, out var id))
                return id;

            id = (uint)_layoutIds.Count + 1;
            var layout = RawValueLayouts.Get(valueType).Clone();
            layout.Id = id;
            _ctx.CurrentRecord.RecordTimelessManagedSample(layout);
            _layoutIds.Add(valueType, id);
            return id;
        }

        // The id of the action's description, declared first if the action is new or changed since: compared without
        // allocating, as an action triggers up to every frame.
        private uint Describe(InputAction action)
        {
            if (_descriptions.TryGetValue(action, out var description) && Describes(description, action))
                return description.Id;

            description = new InputActionDescription
                { Id = ++_lastDescriptionId, Name = GetActionName(action), Type = ToPayload(action.type) };
            // The path in effect, which a runtime rebinding overrides.
            foreach (var binding in action.bindings)
                description.BindingPaths.Add(binding.effectivePath ?? "");
            _ctx.CurrentRecord.RecordDeclaration(description);
            _descriptions[action] = description;
            return description.Id;
        }

        internal static bool Describes(InputActionDescription description, InputAction action)
        {
            var bindings = action.bindings;
            if (description.Type != ToPayload(action.type) || description.BindingPaths.Count != bindings.Count)
                return false;

            for (var i = 0; i < bindings.Count; i++)
            {
                if (description.BindingPaths[i] != (bindings[i].effectivePath ?? ""))
                    return false;
            }

            return IsNameOf(description.Name, action);
        }

        // Whether the name is the action's (see GetActionName), without building it.
        private static bool IsNameOf(string name, InputAction action)
        {
            var mapName = action.actionMap?.name;
            var actionName = action.name ?? "";
            if (string.IsNullOrEmpty(mapName))
                return name == actionName;

            return name.Length == mapName.Length + 1 + actionName.Length &&
                   name.StartsWith(mapName, StringComparison.Ordinal) && name[mapName.Length] == '/' &&
                   name.EndsWith(actionName, StringComparison.Ordinal);
        }

        private void OnBeforeInputUpdate() => _inputClockOffset = MeasureInputClockOffset();

        private double MeasureInputClockOffset() => _ctx.CurrentRecord.Time / 1e9 - InputState.currentTime;

        // When the input happened, on the record clock, rather than when it was processed, up to a frame later.
        internal static ulong ToRecordTime(double eventTime, double inputClockOffset) =>
            (ulong)(Math.Max(0, eventTime + inputClockOffset) * 1e9);

        // An earlier listener can reset the action from its own callback (e.g. disable its map), which wipes its state:
        // its time, control and value are then unknown.
        private static bool IsReset(InputAction.CallbackContext context) =>
            context.phase is InputActionPhase.Waiting or InputActionPhase.Disabled;

        private static Sample.Unity.InputActionType ToPayload(InputActionType type) => type switch
        {
            InputActionType.Value => Sample.Unity.InputActionType.Value,
            InputActionType.Button => Sample.Unity.InputActionType.Button,
            InputActionType.PassThrough => Sample.Unity.InputActionType.Passthrough,
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, null)
        };

        /// <param name="action">The id of the action's description.</param>
        internal static Sample.Unity.InputAction CreateSample(InputAction.CallbackContext context,
            Sample.Unity.InputActionPhase phase, uint action)
        {
            var sample = new Sample.Unity.InputAction { Action = action, Phase = phase };

            if (IsReset(context))
                return sample;

            if (context.action.type == InputActionType.Button)
            {
                sample.PressPoint = context.control is ButtonControl button
                    ? button.pressPointOrDefault
                    : InputSystem.settings.defaultButtonPressPoint;
            }

            // Read with the value's own type, which does not box it.
            var valueType = context.valueType;

            if (valueType == typeof(float))
                sample.Float = context.ReadValue<float>();
            else if (valueType == typeof(Vector2))
                sample.Vector2 = context.ReadValue<Vector2>().ToPayload();
            else if (valueType == typeof(Vector3))
                sample.Vector3 = context.ReadValue<Vector3>().ToPayload();
            else if (valueType == typeof(Quaternion))
                sample.Quaternion = context.ReadValue<Quaternion>().ToPayload();
            else if (valueType == typeof(int))
                sample.Integer = context.ReadValue<int>();
            else if (valueType == typeof(bool))
                sample.Boolean = context.ReadValue<bool>();
            else if (valueType == typeof(double))
                sample.Double = context.ReadValue<double>();
            else if (valueType != null && RawValueLayouts.Get(valueType) is { } layout)
                sample.Raw = ReadRawValue(context, layout);

            return sample;
        }

        private static unsafe RawValue ReadRawValue(InputAction.CallbackContext context, RawValueLayout layout)
        {
            var data = new byte[layout.Size];
            if (data.Length > 0)
            {
                fixed (byte* buffer = data)
                    context.ReadValue(buffer, data.Length);
            }

            return new RawValue { Data = UnsafeByteOperations.UnsafeWrap(data) };
        }
    }
}
#endif
