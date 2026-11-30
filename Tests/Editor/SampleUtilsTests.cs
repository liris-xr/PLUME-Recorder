using System.Text.RegularExpressions;
using NUnit.Framework;
using PLUME.Core.Utils;
using UnityEngine;
using UnityEngine.TestTools;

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
                LogAssert.Expect(LogType.Warning, new Regex(@"'1234' on 'Cameras/Broken Camera' \(Camera\)"));
                using (SampleUtils.ConvertingObject(camera))
                    ((UnityEngine.Rendering.ShadowCastingMode)1234).ToPayload();
            }
            finally
            {
                Object.DestroyImmediate(parent);
            }
        }
    }
}
