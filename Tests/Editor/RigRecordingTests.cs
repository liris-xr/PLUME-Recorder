using System.Collections.Generic;
using System.Linq;
using Google.Protobuf;
using NUnit.Framework;
using PLUME.Base.Module.Unity.XR;
using PLUME.Core.Object.SafeRef;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Core.Settings;
using PLUME.Sample.Unity.XR;
using Unity.Collections;
using UnityEngine;
#if INPUT_SYSTEM_ENABLED
using UnityEngine.InputSystem;
using TrackedPoseDriver = UnityEngine.InputSystem.XR.TrackedPoseDriver;
#endif
#if XR_CORE_UTILS_ENABLED
using Unity.XR.CoreUtils;
#endif

namespace Tests.Editor
{
    /// <summary>
    /// The structure of an XR rig: what anchors the tracking space in the scene, and what moves the camera in it.
    /// </summary>
    [TestFixture]
    public class RigRecordingTests
    {
        private RecorderContext _ctx;
        private IRecorderModule _module;
        private readonly List<GameObject> _created = new();
        private int _frame;

        [TearDown]
        public void TearDown()
        {
            if (_module != null)
            {
                _ctx.Status = RecorderStatus.Stopped;
                _module.StopRecording(_ctx);
                _module.Destroy(_ctx);
                _module = null;
            }

            foreach (var go in _created)
                Object.DestroyImmediate(go);
            _created.Clear();
        }

#if INPUT_SYSTEM_ENABLED
        [Test]
        public void TrackedPoseDriver_IsRecordedWithTheBindingsOfItsInputs_AgainWhenRebound()
        {
            var driver = Record<TrackedPoseDriver>(new TrackedPoseDriverRecorderModule());
            driver.positionInput = new InputActionProperty(new InputAction(binding: "<XRHMD>/centerEyePosition"));
            driver.rotationInput = new InputActionProperty(new InputAction(binding: "<XRHMD>/centerEyeRotation"));
            driver.trackingType = TrackedPoseDriver.TrackingType.RotationAndPosition;

            var created = RunFrame<TrackedPoseDriverUpdate>().Single();
            var unchanged = RunFrame<TrackedPoseDriverUpdate>();
            driver.positionInput.action.ApplyBindingOverride("<XRHMD>/devicePosition");
            var rebound = RunFrame<TrackedPoseDriverUpdate>().Single();

            Assert.That(created.TrackingType, Is.EqualTo(TrackingType.RotationAndPosition));
            Assert.That(created.PositionInput.Paths, Is.EqualTo(new[] { "<XRHMD>/centerEyePosition" }));
            Assert.That(created.RotationInput.Paths, Is.EqualTo(new[] { "<XRHMD>/centerEyeRotation" }));
            Assert.That(unchanged, Is.Empty);
            Assert.That(rebound.PositionInput.Paths, Is.EqualTo(new[] { "<XRHMD>/devicePosition" }));
            Assert.That(rebound.RotationInput, Is.Null);
        }
#endif

#if XR_CORE_UTILS_ENABLED
        [Test]
        public void XROrigin_IsRecordedWithItsCameraAndTrackingOrigin()
        {
            var camera = new GameObject("Camera").AddComponent<Camera>();
            _created.Add(camera.gameObject);
            var origin = Record<XROrigin>(new XROriginRecorderModule());
            origin.Camera = camera;
            origin.CameraFloorOffsetObject = camera.gameObject;
            origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor;
            origin.CameraYOffset = 1.5f;

            var update = RunFrame<XROriginUpdate>().Single();

            Assert.That(update.Camera.Id, Is.Not.Zero);
            Assert.That(update.CameraFloorOffsetObject.Id, Is.Not.Zero);
            Assert.That(update.RequestedTrackingOriginMode, Is.EqualTo(RequestedTrackingOriginMode.Floor));
            Assert.That(update.CameraYOffset, Is.EqualTo(1.5f));
        }
#endif

        private T Record<T>(IRecorderModule module) where T : Component
        {
            _module = module;
            _ctx = new RecorderContext(new List<IRecorderModule> { module }.AsReadOnly(), new SafeRefProvider(),
                new InMemorySettingsProvider());
            module.Create(_ctx);
            module.StartRecording(_ctx);
            _ctx.Status = RecorderStatus.Recording;
            _frame = 0;

            var go = new GameObject("rig");
            _created.Add(go);
            var component = go.AddComponent<T>();
            ((IObjectRecorderModule)module).StartRecordingObject(
                _ctx.SafeRefProvider.GetOrCreateComponentSafeRef(component), true, _ctx);
            return component;
        }

        // The samples of the given type in the frame the module records.
        private List<TSample> RunFrame<TSample>() where TSample : IMessage<TSample>, new()
        {
            var frameInfo = new FrameInfo((ulong)_frame, _frame++);
            var module = (IFrameDataRecorderModule)_module;
            module.BeforeEnqueueFrameData(frameInfo, _ctx);
            module.EnqueueFrameData(frameInfo, _ctx);
            module.AfterEnqueueFrameData(frameInfo, _ctx);

            var output = new NativeList<byte>(Allocator.Persistent);
            try
            {
                module.SerializeFrameDataTo(frameInfo, output);
                return PLUME.Sample.Unity.Frame.Parser.ParseFrom(output.AsArray().ToArray()).Data
                    .Where(data => data.Is(new TSample().Descriptor))
                    .Select(data => data.Unpack<TSample>())
                    .ToList();
            }
            finally
            {
                output.Dispose();
            }
        }
    }
}
