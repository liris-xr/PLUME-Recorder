#if INPUT_SYSTEM_ENABLED
using System;
using System.Linq;
using NUnit.Framework;
using PLUME.Core.Utils;
using PLUME.Sample.Unity;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.XR;

namespace Tests.Editor
{
    /// <summary>
    /// Layouts are measured from the running types, so that readers decode raw values without knowing their types.
    /// </summary>
    [TestFixture]
    public class RawValueLayoutsTests
    {
        [Test]
        public void ExplicitLayout_HasTheFieldOffsets()
        {
            var layout = RawValueLayouts.Get(typeof(PoseState));

            Assert.That(layout.Type, Is.EqualTo("UnityEngine.InputSystem.XR.PoseState"));
            Assert.That(layout.Size, Is.EqualTo(60));
            Assert.That(Describe(layout), Is.EqualTo(new[]
            {
                "isTracked@0:Bool", "trackingState@4:Uint32", "position.x@8:Float32", "position.y@12:Float32",
                "position.z@16:Float32", "rotation.x@20:Float32", "rotation.y@24:Float32", "rotation.z@28:Float32",
                "rotation.w@32:Float32", "velocity.x@36:Float32", "velocity.y@40:Float32", "velocity.z@44:Float32",
                "angularVelocity.x@48:Float32", "angularVelocity.y@52:Float32", "angularVelocity.z@56:Float32"
            }));
        }

        [Test]
        public void EnumField_HasItsMembers()
        {
            var trackingState = RawValueLayouts.Get(typeof(PoseState)).Fields.Single(f => f.Name == "trackingState");

            Assert.That(trackingState.Enumeration.Flags, Is.True);
            Assert.That(trackingState.Enumeration.Members.Select(m => $"{m.Name}={m.Value}"),
                Does.Contain("Position=1").And.Contain("Rotation=2"));
            Assert.That(RawValueLayouts.Get(typeof(PoseState)).Fields.Single(f => f.Name == "isTracked").Enumeration,
                Is.Null);
        }

        [Test]
        public void FixedBuffer_IsOneFieldOfItsLength()
        {
            var keys = RawValueLayouts.Get(typeof(KeyboardState)).Fields.Single();

            Assert.That(keys.Name, Is.EqualTo("keys"));
            Assert.That(keys.Type, Is.EqualTo(ScalarType.Uint8));
            Assert.That(keys.Count, Is.GreaterThan(1));
        }

        [Test]
        public void ScalarType_IsOneValueField() =>
            Assert.That(Describe(RawValueLayouts.Get(typeof(uint))), Is.EqualTo(new[] { "value@0:Uint32" }));

        [Test]
        public void ReferenceType_IsRejected() =>
            Assert.Throws<NotSupportedException>(() => RawValueLayouts.Get(typeof(string)));

        private static string[] Describe(RawValueLayout layout) =>
            layout.Fields.Select(f => $"{f.Name}@{f.Offset}:{f.Type}").ToArray();
    }
}
#endif
