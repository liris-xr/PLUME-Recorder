using UnityEngine;

namespace PLUME.Base.Module.Unity.Common
{
    public static class AnimatedComponents
    {
        /// <summary>
        /// Whether an animator (or legacy animation) above the component can write its state, which it does without
        /// any hook or notification.
        /// </summary>
        public static bool CanBeAnimated(Component component) =>
            component.GetComponentInParent<Animator>(true) != null ||
            component.GetComponentInParent<Animation>(true) != null;

        public static bool IsAnimator(Component component) => component is Animator or Animation;
    }
}
