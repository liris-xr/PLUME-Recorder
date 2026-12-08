#if INPUT_SYSTEM_ENABLED
using PLUME.Core.Recorder;
using System;
using Google.Protobuf.WellKnownTypes;
using PLUME.Base.Module.Unity.Common;
using PLUME.Core.Utils;
using PLUME.Sample.Unity;
using PLUME.Sample.Unity.XR;
using UnityEngine.InputSystem;
using UnityEngine.Scripting;
using InputAction = UnityEngine.InputSystem.InputAction;
using TrackedPoseDriver = UnityEngine.InputSystem.XR.TrackedPoseDriver;

namespace PLUME.Base.Module.Unity.XR
{
    /// <summary>
    /// Records the tracked pose drivers of the Input System, which move the camera of an XR rig to the tracked pose:
    /// polled every frame, as they are few and cheap to read.
    /// </summary>
    [Preserve]
    public class TrackedPoseDriverRecorderModule : PolledComponentRecorderModule<TrackedPoseDriver,
        TrackedPoseDriverRecorderModule.State, TrackedPoseDriverCreate, TrackedPoseDriverDestroy,
        TrackedPoseDriverUpdate, Empty>
    {
        public struct State
        {
            public bool Enabled;
            public TrackedPoseDriver.TrackingType TrackingType;
            public TrackedPoseDriver.UpdateType UpdateType;
            public bool IgnoreTrackingState;
            public InputAction PositionInput;
            public InputAction RotationInput;

            // Recorded only: the effective paths of the bindings of the inputs, compared with the current ones.
            public string[] PositionPaths;
            public string[] RotationPaths;
        }

        protected override TrackedPoseDriverCreate CreateCreateSample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override TrackedPoseDriverDestroy CreateDestroySample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override TrackedPoseDriverUpdate CreateUpdateSample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override State ReadState(TrackedPoseDriver driver) => new()
        {
            Enabled = driver.enabled,
            TrackingType = driver.trackingType,
            UpdateType = driver.updateType,
            IgnoreTrackingState = driver.ignoreTrackingState,
            PositionInput = driver.positionInput.action,
            RotationInput = driver.rotationInput.action
        };

        protected override void WriteChanges(bool full, ref State r, in State c, UpdateSampleBuilder sample,
            RecorderContext ctx)
        {
            if (StateDiff.Take(full, ref r.Enabled, c.Enabled))
                sample.Get().Enabled = c.Enabled;
            if (StateDiff.Take(full, ref r.TrackingType, c.TrackingType))
                sample.Get().TrackingType = ToPayload(c.TrackingType);
            if (StateDiff.Take(full, ref r.UpdateType, c.UpdateType))
                sample.Get().UpdateType = ToPayload(c.UpdateType);
            if (StateDiff.Take(full, ref r.IgnoreTrackingState, c.IgnoreTrackingState))
                sample.Get().IgnoreTrackingState = c.IgnoreTrackingState;
            if (full || !HasPaths(c.PositionInput, r.PositionPaths))
                sample.Get().PositionInput = ToPayload(r.PositionPaths = GetPaths(c.PositionInput));
            if (full || !HasPaths(c.RotationInput, r.RotationPaths))
                sample.Get().RotationInput = ToPayload(r.RotationPaths = GetPaths(c.RotationInput));
        }

        // Compared every poll without allocating: the paths change only when an input is rebound or replaced.
        private static bool HasPaths(InputAction input, string[] paths)
        {
            if (paths == null)
                return false;
            if (input == null)
                return paths.Length == 0;

            var bindings = input.bindings;
            if (bindings.Count != paths.Length)
                return false;

            for (var i = 0; i < paths.Length; i++)
            {
                if ((bindings[i].effectivePath ?? "") != paths[i])
                    return false;
            }

            return true;
        }

        private static string[] GetPaths(InputAction input)
        {
            if (input == null)
                return Array.Empty<string>();

            var bindings = input.bindings;
            var paths = new string[bindings.Count];
            for (var i = 0; i < paths.Length; i++)
                paths[i] = bindings[i].effectivePath ?? "";
            return paths;
        }

        private static InputBindingPaths ToPayload(string[] paths) => new() { Paths = { paths } };

        private static Sample.Unity.XR.TrackingType ToPayload(TrackedPoseDriver.TrackingType trackingType) =>
            trackingType switch
            {
                TrackedPoseDriver.TrackingType.RotationAndPosition => Sample.Unity.XR.TrackingType.RotationAndPosition,
                TrackedPoseDriver.TrackingType.RotationOnly => Sample.Unity.XR.TrackingType.RotationOnly,
                TrackedPoseDriver.TrackingType.PositionOnly => Sample.Unity.XR.TrackingType.PositionOnly,
                _ => SampleUtils.UnknownEnumValue<TrackedPoseDriver.TrackingType, Sample.Unity.XR.TrackingType>(
                    trackingType)
            };

        private static Sample.Unity.XR.UpdateType ToPayload(TrackedPoseDriver.UpdateType updateType) =>
            updateType switch
            {
                TrackedPoseDriver.UpdateType.UpdateAndBeforeRender => Sample.Unity.XR.UpdateType.UpdateAndBeforeRender,
                TrackedPoseDriver.UpdateType.Update => Sample.Unity.XR.UpdateType.Update,
                TrackedPoseDriver.UpdateType.BeforeRender => Sample.Unity.XR.UpdateType.BeforeRender,
                _ => SampleUtils.UnknownEnumValue<TrackedPoseDriver.UpdateType, Sample.Unity.XR.UpdateType>(updateType)
            };
    }
}
#endif
