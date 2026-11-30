using System.Collections.Generic;
using PLUME.Core.Object.SafeRef;
using PLUME.Core.Recorder.Module.Frame;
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

        /// <summary>
        /// Marks the recorded objects under <paramref name="component"/> as animated if it is an animator, added after
        /// they started being recorded.
        /// </summary>
        public static void MarkAnimatedUnder<T>(Component component, IReadOnlyList<T> recorded,
            RecordedObjectStates<bool> animated) where T : IObjectSafeRef
        {
            if (component is not (Animator or Animation))
                return;

            for (var i = 0; i < recorded.Count; i++)
            {
                var obj = recorded[i].Object;
                if (obj == null)
                    continue;

                var transform = obj is UnityEngine.GameObject go ? go.transform : ((Component)obj).transform;
                if (transform.IsChildOf(component.transform))
                    animated[i] = true;
            }
        }
    }
}
