using System.Collections.Generic;
using PLUME.Core.Object.SafeRef;
using PLUME.Core.Recorder.Module.Frame;
using UnityEngine;

namespace PLUME.Base.Module.Unity.Common
{
    public static class AnimatedComponents
    {
        /// <summary>
        /// The animator (or legacy animation) above the component, which can write its state without any hook or
        /// notification, or null.
        /// </summary>
        public static Behaviour FindAnimator(Component component)
        {
            var animator = component.GetComponentInParent<Animator>(true);
            return animator != null ? animator : component.GetComponentInParent<Animation>(true);
        }

        /// <summary>
        /// Whether the animator can currently write the state of the components under it: an animator writes nothing
        /// without a controller or a timeline playing on it. Not tied to the hierarchy being active, as an animator
        /// can deactivate its own game object.
        /// </summary>
        public static bool IsAnimating(Behaviour animator) =>
            animator != null && animator.enabled && animator switch
            {
                Animator a => a.hasBoundPlayables,
                Animation a => a.isPlaying,
                _ => false
            };

        /// <summary>
        /// Answers <see cref="IsAnimating"/> once for consecutive objects sharing an animator, as recorded objects of a
        /// same hierarchy are, within a single pass over the recorded objects.
        /// </summary>
        public struct AnimatingQuery
        {
            private Behaviour _animator;
            private bool _isAnimating;

            public bool IsAnimating(Behaviour animator)
            {
                if (ReferenceEquals(animator, _animator))
                    return _isAnimating;

                _animator = animator;
                return _isAnimating = AnimatedComponents.IsAnimating(animator);
            }
        }

        /// <summary>
        /// Assigns <paramref name="component"/>, if it is an animator, to the recorded objects under it that had none
        /// when they started being recorded.
        /// </summary>
        public static void AssignAddedAnimator<T>(Component component, IReadOnlyList<T> recorded,
            RecordedObjectStates<Behaviour> animators) where T : IObjectSafeRef
        {
            if (component is not (Animator or Animation))
                return;

            for (var i = 0; i < recorded.Count; i++)
            {
                var obj = recorded[i].Object;
                if (obj == null || animators[i] != null)
                    continue;

                var transform = obj is UnityEngine.GameObject go ? go.transform : ((Component)obj).transform;
                if (transform.IsChildOf(component.transform))
                    animators[i] = (Behaviour)component;
            }
        }
    }
}
