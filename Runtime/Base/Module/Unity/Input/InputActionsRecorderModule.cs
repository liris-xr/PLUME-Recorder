#if INPUT_SYSTEM_ENABLED
using System;
using System.Collections.Generic;
using System.Linq;
using Google.Protobuf;
using PLUME.Core;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module;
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
using Logger = PLUME.Core.Logger;

namespace PLUME.Base.Module.Unity.Input
{
    [Preserve]
    public class InputActionsRecorderModule : RecorderModule
    {
        private RecorderContext _ctx;
        private readonly HashSet<InputAction> _subscribedActions = new();

        private readonly HashSet<Type> _recordedLayouts = new();

        // Record time minus Input System time, in seconds. Measured before each input update rather than per callback,
        // so that the callbacks of one event (e.g. started and performed) get the same timestamp, and kept close to the
        // clocks' drift.
        private double _inputClockOffset;

        protected override void OnStartRecording(RecorderContext ctx)
        {
            base.OnStartRecording(ctx);
            _ctx = ctx;

            MeasureInputClockOffset();
            InputSystem.onBeforeUpdate += MeasureInputClockOffset;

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
            InputSystem.onBeforeUpdate -= MeasureInputClockOffset;
            InputSystem.onActionChange -= OnActionChange;

            foreach (var action in _subscribedActions)
            {
                action.started -= OnActionTriggered;
                action.performed -= OnActionTriggered;
                action.canceled -= OnActionTriggered;
            }

            _subscribedActions.Clear();
            _recordedLayouts.Clear();
        }

        private void Subscribe(InputAction action)
        {
            if (!_subscribedActions.Add(action))
                return;

            action.started += OnActionTriggered;
            action.performed += OnActionTriggered;
            action.canceled += OnActionTriggered;
        }

        private void OnActionChange(object obj, InputActionChange change)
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
            }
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

        private void OnActionTriggered(InputAction.CallbackContext context)
        {
            if (!_ctx.IsRecordingWith(this))
                return;

            // Called by the Input System: an exception escaping it would skip the application's own callbacks.
            try
            {
                var sample = CreateSample(context);

                if (sample.ValueCase == Sample.Unity.InputAction.ValueOneofCase.Raw &&
                    _recordedLayouts.Add(context.valueType))
                    _ctx.CurrentRecord.RecordTimelessManagedSample(RawValueLayouts.Get(context.valueType));

                var timestamp = ToRecordTime(context.time, _inputClockOffset);
                _ctx.CurrentRecord.RecordTimestampedManagedSample(sample, timestamp);
            }
            catch (Exception e)
            {
                ErrorReporter.Report($"{nameof(InputActionsRecorderModule)}.{nameof(OnActionTriggered)}",
                    "Failed to record an input action. That action is missing from the record.", e);
            }
        }

        private void MeasureInputClockOffset() =>
            _inputClockOffset = _ctx.CurrentRecord.Time / 1e9 - InputState.currentTime;

        // When the input happened, on the record clock, rather than when it was processed, up to a frame later.
        internal static ulong ToRecordTime(double eventTime, double inputClockOffset) =>
            (ulong)(Math.Max(0, eventTime + inputClockOffset) * 1e9);

        internal static Sample.Unity.InputAction CreateSample(InputAction.CallbackContext context)
        {
            var sample = new Sample.Unity.InputAction { Name = GetActionName(context.action) };

            // The path in effect, which a runtime rebinding overrides.
            foreach (var binding in context.action.bindings)
                sample.BindingPaths.Add(binding.effectivePath ?? "");

            sample.Type = context.action.type switch
            {
                InputActionType.Value => Sample.Unity.InputActionType.Value,
                InputActionType.Button => Sample.Unity.InputActionType.Button,
                InputActionType.PassThrough => Sample.Unity.InputActionType.Passthrough,
                _ => throw new ArgumentOutOfRangeException()
            };

            sample.Phase = context.phase switch
            {
                InputActionPhase.Started => Sample.Unity.InputActionPhase.Started,
                InputActionPhase.Performed => Sample.Unity.InputActionPhase.Performed,
                InputActionPhase.Canceled => Sample.Unity.InputActionPhase.Canceled,
                _ => Sample.Unity.InputActionPhase.Unspecified
            };

            if (context.action.type == InputActionType.Button)
                sample.Button = ReadButtonState(context);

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
            else if (valueType != null)
                sample.Raw = ReadRawValue(context, RawValueLayouts.Get(valueType));

            return sample;
        }

        // The press point that InputAction.IsPressed uses, which Unity updates before calling back.
        private static ButtonState ReadButtonState(InputAction.CallbackContext context)
        {
            var pressPoint = context.control is ButtonControl button
                ? button.pressPointOrDefault
                : InputSystem.settings.defaultButtonPressPoint;

            return new ButtonState { Pressed = context.action.IsPressed(), PressPoint = pressPoint };
        }

        private static unsafe RawValue ReadRawValue(InputAction.CallbackContext context, RawValueLayout layout)
        {
            var data = new byte[layout.Size];
            if (data.Length > 0)
            {
                fixed (byte* buffer = data)
                    context.ReadValue(buffer, data.Length);
            }

            return new RawValue { Type = layout.Type, Data = UnsafeByteOperations.UnsafeWrap(data) };
        }
    }
}
#endif
