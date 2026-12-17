using NUnit.Framework;
using PLUME.Base.Module.Unity.Camera;
using UnityEngine;
using EyeView = PLUME.Base.Module.Unity.Camera.CameraRecorderModule.EyeView;
using EyeViews = PLUME.Base.Module.Unity.Camera.CameraRecorderModule.EyeViews;

namespace Tests.Editor
{
    [TestFixture]
    public class CameraEyeViewsTests
    {
        private static EyeViews Stereo(float ipd, float fieldOfView) => new()
        {
            Count = 2,
            Left = new EyeView
            {
                CameraToEye = Matrix4x4.Translate(new Vector3(ipd / 2, 0, 0)),
                Projection = Matrix4x4.Perspective(fieldOfView, 0.9f, 0.1f, 1000f)
            },
            Right = new EyeView
            {
                CameraToEye = Matrix4x4.Translate(new Vector3(-ipd / 2, 0, 0)),
                Projection = Matrix4x4.Perspective(fieldOfView, 0.9f, 0.1f, 1000f)
            }
        };

        [Test]
        public void EyeViews_ChangeOnlyWhenAnEyeChanges()
        {
            var recorded = Stereo(0.064f, 100f);

            Assert.That(EyeViews.Changed(recorded, Stereo(0.064f + 1e-6f, 100f)), Is.False,
                "Float noise from the head moving should not be recorded.");
            Assert.That(EyeViews.Changed(recorded, Stereo(0.066f, 100f)), Is.True,
                "An IPD adjustment should be recorded.");
            Assert.That(EyeViews.Changed(recorded, Stereo(0.064f, 90f)), Is.True,
                "A field of view change should be recorded.");
            Assert.That(EyeViews.Changed(recorded, new EyeViews()), Is.True,
                "XR stopping should be recorded.");
        }

        [Test]
        public void CameraWithoutXRDisplay_HasNoEyeViews()
        {
            var camera = new GameObject("camera").AddComponent<Camera>();
            try
            {
                Assert.That(CameraRecorderModule.ReadEyeViews(camera).Count, Is.Zero);
                Assert.That(new EyeViews().ToPayload().Left, Is.Null);
            }
            finally
            {
                Object.DestroyImmediate(camera.gameObject);
            }
        }
    }
}
