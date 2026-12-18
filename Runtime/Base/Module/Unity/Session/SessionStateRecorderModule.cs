using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Sample.Unity;
using UnityEngine;
using UnityEngine.Scripting;
#if VR_MODULE_ENABLED
using UnityEngine.XR;
#endif
#if OPENXR_1_11_ENABLED
using UnityEngine.XR.OpenXR;
#endif

namespace PLUME.Base.Module.Unity.Session
{
    /// <summary>
    /// Records whether the user could see and use the application: the focus of its window, and while XR runs, the
    /// focus of the XR session and whether the user wears the headset. At the start, at keyframes and when one changes,
    /// checked every recorded frame: XR notifies none of them.
    /// </summary>
    [Preserve]
    public class SessionStateRecorderModule : FrameDataRecorderModule<NoFrameData>
    {
        // Null when it must be recorded whatever it is: at the start and at keyframes.
        private (bool ApplicationFocused, bool? XRFocused, bool? UserPresent)? _recorded;

        protected override void OnStartRecording(RecorderContext ctx)
        {
            base.OnStartRecording(ctx);
            _recorded = null;
            Record(ctx);
        }

        protected override void OnKeyframe(RecorderContext ctx)
        {
            base.OnKeyframe(ctx);
            _recorded = null;
            Record(ctx);
        }

        protected override void OnUpdate(ulong deltaTime, RecorderContext ctx)
        {
            base.OnUpdate(deltaTime, ctx);
            Record(ctx);
        }

        protected override NoFrameData CollectFrameData(FrameInfo frameInfo, RecorderContext ctx) => null;

        private void Record(RecorderContext ctx)
        {
            var state = GetState();
            if (_recorded == state)
                return;

            _recorded = state;
            var sample = new SessionStateUpdate { ApplicationFocused = state.ApplicationFocused };
            if (state.XRFocused is { } xrFocused)
                sample.XrFocused = xrFocused;
            if (state.UserPresent is { } userPresent)
                sample.UserPresent = userPresent;
            ctx.CurrentRecord.RecordTimestampedManagedSample(sample);
        }

        // Unknown while XR does not run.
        private static (bool ApplicationFocused, bool? XRFocused, bool? UserPresent) GetState()
        {
            bool? xrFocused = null;
            bool? userPresent = null;
#if VR_MODULE_ENABLED
            if (XRSettings.isDeviceActive)
            {
#if OPENXR_1_11_ENABLED
                xrFocused = OpenXRUtility.IsSessionFocused;
                userPresent = OpenXRUtility.IsUserPresent;
#else
                // Without the OpenXR plugin, as the XR provider reports it, if it does.
                var head = InputDevices.GetDeviceAtXRNode(XRNode.Head);
                if (head.TryGetFeatureValue(CommonUsages.userPresence, out var present))
                    userPresent = present;
#endif
            }
#endif
            return (Application.isFocused, xrFocused, userPresent);
        }
    }
}
