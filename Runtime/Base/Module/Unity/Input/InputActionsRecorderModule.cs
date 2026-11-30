#if INPUT_SYSTEM_ENABLED
using System;
using System.Collections.Generic;
using System.Linq;
using PLUME.Core;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module;
using PLUME.Core.Utils;
using PLUME.Sample.Unity;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.Scripting;
using InputAction = UnityEngine.InputSystem.InputAction;
using InputActionType = UnityEngine.InputSystem.InputActionType;
using Logger = PLUME.Core.Logger;

namespace PLUME.Base.Module.Unity.Input
{
    [Preserve]
    public class InputActionsRecorderModule : RecorderModule
    {
        private RecorderContext _ctx;
        private List<InputAction> _enabledActions;

        protected override void OnStartRecording(RecorderContext ctx)
        {
            base.OnStartRecording(ctx);
            _ctx = ctx;

            _enabledActions = InputSystem.ListEnabledActions();

            foreach (var action in _enabledActions)
            {
                action.performed += OnActionPerformed;
            }

            if (_enabledActions.Count == 0)
            {
                Logger.LogWarning("No enabled input action found. No input action will be recorded.");
            }
            else
            {
                var actionMapNames = _enabledActions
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

                var actionNames = _enabledActions.Select(GetActionName).OrderBy(name => name);
                Logger.Log($"Recording {_enabledActions.Count} input action(s): {string.Join(", ", actionNames)}");
            }
        }

        protected override void OnStopRecording(RecorderContext ctx)
        {
            base.OnStopRecording(ctx);

            // Null when OnStartRecording failed before listing the actions.
            if (_enabledActions == null)
                return;
            
            foreach (var action in _enabledActions)
            {
                action.performed -= OnActionPerformed;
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

        private void OnActionPerformed(InputAction.CallbackContext context)
        {
            if (!_ctx.IsRecordingWith(this))
                return;

            // Called by the Input System: an exception escaping it would skip the application's own callbacks.
            try
            {
                var inputActionSample = new Sample.Unity.InputAction { Name = GetActionName(context.action) };

                // The path in effect, which a runtime rebinding overrides.
                foreach (var binding in context.action.bindings)
                    inputActionSample.BindingPaths.Add(binding.effectivePath ?? "");

                // TODO: add support for composite actions
                switch (context.action.type)
                {
                    case InputActionType.Value:
                        inputActionSample.Type = Sample.Unity.InputActionType.Value;
                        break;
                    case InputActionType.Button:
                        inputActionSample.Type = Sample.Unity.InputActionType.Button;
                        break;
                    case InputActionType.PassThrough:
                        inputActionSample.Type = Sample.Unity.InputActionType.Passthrough;
                        break;
                    default:
                        throw new ArgumentOutOfRangeException();
                }

                if (context.action.type == InputActionType.Button)
                {
                    var b = context.ReadValueAsButton();
                    var f = context.ReadValue<float>();

                    var buttonValue = new ButtonValue
                    {
                        Boolean = b,
                        Float = f
                    };

                    if (context.control is ButtonControl btnControl)
                        buttonValue.Threshold = btnControl.pressPointOrDefault;
                    else
                        buttonValue.Threshold = InputSystem.settings.defaultButtonPressPoint;

                    inputActionSample.Button = buttonValue;
                }
                else
                {
                    var value = context.ReadValueAsObject();

                    switch (value)
                    {
                        case bool b:
                            inputActionSample.Boolean = b;
                            break;
                        case int i:
                            inputActionSample.Integer = i;
                            break;
                        case float f:
                            inputActionSample.Float = f;
                            break;
                        case double d:
                            inputActionSample.Double = d;
                            break;
                        case Vector2 vec2:
                            inputActionSample.Vector2 = vec2.ToPayload();
                            break;
                        case Vector3 vec3:
                            inputActionSample.Vector3 = vec3.ToPayload();
                            break;
                        case Quaternion q:
                            inputActionSample.Quaternion = q.ToPayload();
                            break;
                    }
                }

                _ctx.CurrentRecord.RecordTimestampedManagedSample(inputActionSample);
            } catch (Exception e)
            {
                ErrorReporter.Report($"{nameof(InputActionsRecorderModule)}.{nameof(OnActionPerformed)}",
                    "Failed to record an input action. That action is missing from the record.", e);
            }
        }
    }
}
#endif
