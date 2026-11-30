#if INPUT_SYSTEM_ENABLED
using NUnit.Framework;
using PLUME.Base.Module.Unity.Input;
using UnityEngine.InputSystem;

namespace Tests.Editor
{
    /// <summary>
    /// Every action is named, including those without action map such as the ones of a tracked pose driver, which
    /// used to throw and be lost.
    /// </summary>
    [TestFixture]
    public class InputActionsRecorderModuleTests
    {
        [Test]
        public void ActionInMap_IsNamedAfterItsMap() =>
            Assert.That(InputActionsRecorderModule.GetActionName(new InputActionMap("Player").AddAction("Move")),
                Is.EqualTo("Player/Move"));

        [Test]
        public void ActionWithoutMap_IsNamedAfterItself() =>
            Assert.That(InputActionsRecorderModule.GetActionName(new InputAction("Position")), Is.EqualTo("Position"));

        [Test]
        public void ActionInUnnamedMap_IsNamedAfterItself() =>
            Assert.That(InputActionsRecorderModule.GetActionName(new InputActionMap().AddAction("Move")),
                Is.EqualTo("Move"));

        [Test]
        public void UnnamedActionWithoutMap_HasAnEmptyName() =>
            Assert.That(InputActionsRecorderModule.GetActionName(new InputAction()), Is.Empty);

        [Test]
        public void EventTime_IsMappedToTheRecordClock() =>
            Assert.That(InputActionsRecorderModule.ToRecordTime(12.5, -10), Is.EqualTo(2_500_000_000));

        [Test]
        public void EventBeforeTheRecord_IsAtItsStart() =>
            Assert.That(InputActionsRecorderModule.ToRecordTime(9, -10), Is.Zero);
    }
}
#endif
