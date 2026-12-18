#if VR_MODULE_ENABLED
using System;
using System.Collections.Generic;
using PLUME.Core;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Core.Utils;
using PLUME.Sample.Unity.Settings;
using UnityEngine;
using UnityEngine.Scripting;
using UnityEngine.XR;
#if XR_MANAGEMENT_ENABLED
using UnityEngine.XR.Management;
#endif
#if OPENXR_ENABLED
using UnityEngine.XR.OpenXR;
#endif
using StereoRenderingMode = PLUME.Sample.Unity.Settings.StereoRenderingMode;

namespace PLUME.Base.Module.Unity.XR
{
    /// <summary>
    /// Records the XR setup while an XR display or input subsystem runs: at the start, at keyframes, each time the
    /// input subsystem updates its tracking origin (e.g. a recenter), and when the rest changes. XR notifies none of
    /// the other changes (e.g. XR started, the display's refresh rate, the play area): they are checked every
    /// second.
    /// </summary>
    [Preserve]
    public class XRSettingsRecorderModule : FrameDataRecorderModule<NoFrameData>
    {
        private const ulong CheckInterval = 1_000_000_000; // in nanoseconds

        private readonly List<XRDisplaySubsystem> _displays = new();
        private readonly List<XRInputSubsystem> _inputs = new();
        private readonly List<Vector3> _boundaryPoints = new();

        private RecorderContext _ctx;
        private XRDisplaySubsystem _display;
        // The input subsystem whose tracking origin updates are counted.
        private XRInputSubsystem _input;
        private uint _trackingOriginUpdates;
        private ulong _nextCheckTime;
        // Null when XR does not run, or when it must be recorded again (at a keyframe).
        private XRSettingsUpdate _recorded;

#if OPENXR_ENABLED
        // Read again only when the display subsystem changes, as the runtime does not change while it runs.
        private string _openXRRuntimeName = "";
        private string _openXRRuntimeVersion = "";
        private string[] _openXRExtensions = Array.Empty<string>();
#endif

        protected override void OnStartRecording(RecorderContext ctx)
        {
            base.OnStartRecording(ctx);
            _ctx = ctx;
            _nextCheckTime = 0;
            _recorded = null;
            Record(false);
        }

        protected override void OnStopRecording(RecorderContext ctx)
        {
            base.OnStopRecording(ctx);
            Track(null, null);
        }

        protected override void OnKeyframe(RecorderContext ctx)
        {
            base.OnKeyframe(ctx);
            var running = _recorded != null;
            _recorded = null;
            if (running)
                Record(false);
        }

        protected override void OnUpdate(ulong deltaTime, RecorderContext ctx)
        {
            base.OnUpdate(deltaTime, ctx);
            var time = ctx.CurrentRecord.Time;
            if (time < _nextCheckTime)
                return;

            _nextCheckTime = time + CheckInterval;
            Record(false);
        }

        protected override NoFrameData CollectFrameData(FrameInfo frameInfo, RecorderContext ctx) => null;

        // Called by Unity: an exception escaping it would skip the application's own handlers.
        private void OnTrackingOriginUpdated(XRInputSubsystem input)
        {
            if (!_ctx.IsRecordingWith(this))
                return;

            try
            {
                Record(true);
            }
            catch (Exception e)
            {
                ErrorReporter.Report($"{nameof(XRSettingsRecorderModule)}.{nameof(OnTrackingOriginUpdated)}",
                    "Failed to record a tracking origin update. It is missing from the record.", e);
            }
        }

        private void Record(bool trackingOriginUpdated)
        {
            Track(FindRunning(_displays), FindRunning(_inputs));
            if (trackingOriginUpdated)
                _trackingOriginUpdates++;

            var sample = _display == null && _input == null ? null : GetSettings();
            if (sample == null ? _recorded == null : sample.Equals(_recorded))
                return;

            // XR stopped: every field empty.
            _ctx.CurrentRecord.RecordTimestampedManagedSample(sample ?? new XRSettingsUpdate());
            _recorded = sample;
        }

        private static T FindRunning<T>(List<T> subsystems) where T : class, ISubsystem
        {
            SubsystemManager.GetSubsystems(subsystems);
            foreach (var subsystem in subsystems)
            {
                if (subsystem.running)
                    return subsystem;
            }

            return null;
        }

        private void Track(XRDisplaySubsystem display, XRInputSubsystem input)
        {
            if (display != _display)
            {
                _display = display;
#if OPENXR_ENABLED
                _openXRRuntimeName = display == null ? "" : OpenXRRuntime.name ?? "";
                _openXRRuntimeVersion = display == null ? "" : OpenXRRuntime.version ?? "";
                _openXRExtensions = display == null ? Array.Empty<string>() : OpenXRRuntime.GetEnabledExtensions();
#endif
            }

            if (input == _input)
                return;

            if (_input != null)
                _input.trackingOriginUpdated -= OnTrackingOriginUpdated;
            _input = input;
            _trackingOriginUpdates = 0;
            if (_input != null)
                _input.trackingOriginUpdated += OnTrackingOriginUpdated;
        }

        private XRSettingsUpdate GetSettings()
        {
            var sample = new XRSettingsUpdate
            {
                Loader = GetActiveLoader(),
                DisplaySubsystem = _display?.subsystemDescriptor.id ?? "",
                DisplayRefreshRate = _display != null && _display.TryGetDisplayRefreshRate(out var refreshRate)
                    ? refreshRate
                    : 0,
                EyeTextureWidth = (uint)XRSettings.eyeTextureWidth,
                EyeTextureHeight = (uint)XRSettings.eyeTextureHeight,
                EyeTextureResolutionScale = XRSettings.eyeTextureResolutionScale,
                StereoRenderingMode = ToPayload(XRSettings.stereoRenderingMode),
                TrackingOriginMode = _input == null
                    ? TrackingOriginMode.Unknown
                    : ToPayload(_input.GetTrackingOriginMode()),
                TrackingOriginUpdates = _trackingOriginUpdates
            };
            if (_input != null && _input.TryGetBoundaryPoints(_boundaryPoints))
            {
                foreach (var point in _boundaryPoints)
                    sample.BoundaryPoints.Add(point.ToPayload());
            }

#if OPENXR_ENABLED
            sample.OpenxrRuntimeName = _openXRRuntimeName;
            sample.OpenxrRuntimeVersion = _openXRRuntimeVersion;
            sample.OpenxrExtensions.Add(_openXRExtensions);
#endif
            return sample;
        }

        private static string GetActiveLoader()
        {
#if XR_MANAGEMENT_ENABLED
            var settings = XRGeneralSettings.Instance;
            var loader = settings == null || settings.Manager == null ? null : settings.Manager.activeLoader;
            return loader == null ? "" : loader.GetType().FullName;
#else
            return "";
#endif
        }

        private static StereoRenderingMode ToPayload(XRSettings.StereoRenderingMode mode) => mode switch
        {
            XRSettings.StereoRenderingMode.MultiPass => StereoRenderingMode.MultiPass,
            XRSettings.StereoRenderingMode.SinglePass => StereoRenderingMode.SinglePass,
            XRSettings.StereoRenderingMode.SinglePassInstanced => StereoRenderingMode.SinglePassInstanced,
            XRSettings.StereoRenderingMode.SinglePassMultiview => StereoRenderingMode.SinglePassMultiview,
            _ => StereoRenderingMode.Unspecified
        };

        private static TrackingOriginMode ToPayload(TrackingOriginModeFlags mode) => mode switch
        {
            TrackingOriginModeFlags.Device => TrackingOriginMode.Device,
            TrackingOriginModeFlags.Floor => TrackingOriginMode.Floor,
            TrackingOriginModeFlags.TrackingReference => TrackingOriginMode.TrackingReference,
            TrackingOriginModeFlags.Unbounded => TrackingOriginMode.Unbounded,
            _ => TrackingOriginMode.Unknown
        };
    }
}
#endif
