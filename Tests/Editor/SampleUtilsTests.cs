using NUnit.Framework;
using PLUME.Core.Utils;
using UnityEngine;

namespace Tests.Editor
{
    [TestFixture]
    public class SampleUtilsTests
    {
        [Test]
        public void UnknownEnumValueWarning_NamesTheConvertedObject()
        {
            var parent = new GameObject("Cameras");
            var camera = new GameObject("Broken Camera").AddComponent<Camera>();
            camera.transform.SetParent(parent.transform);

            try
            {
                // Unity's setters reject such values: only corrupted serialized data holds them.
                using var logs = new LogCapture();
                using (SampleUtils.ConvertingObject(camera))
                    ((UnityEngine.Rendering.ShadowCastingMode)1234).ToPayload();

                Assert.That(logs.Messages, Has.Some.Contains("'1234' on 'Cameras/Broken Camera' (Camera)"));
            }
            finally
            {
                Object.DestroyImmediate(parent);
            }
        }
    }
}
