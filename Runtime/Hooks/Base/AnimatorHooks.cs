using System;
using PLUME.Core.Hooks;
using UnityEngine;
using UnityEngine.Scripting;

namespace PLUME.Base.Hooks
{
    /// <summary>Animator triggers, which are usually consumed in the frame they are set, before being polled.</summary>
    [Preserve]
    public class AnimatorHooks : IRegisterHooksCallback
    {
        public delegate void OnTriggerSetDelegate(Animator animator, int nameHash);

        public static event OnTriggerSetDelegate OnTriggerSet = delegate { };

        public void RegisterHooks(HooksRegistry hooksRegistry)
        {
            foreach (var nameType in new[] { typeof(string), typeof(int) })
                hooksRegistry.RegisterHook(
                    typeof(AnimatorHooks).GetMethod(nameof(SetTriggerAndNotify), new[] { typeof(Animator), nameType }),
                    typeof(Animator).GetMethod(nameof(Animator.SetTrigger), new[] { nameType }));
        }

        internal static void NotifyTriggerSet(Animator animator, int nameHash)
        {
            try
            {
                OnTriggerSet(animator, nameHash);
            }
            catch (Exception e)
            {
                HookErrors.Report($"{nameof(AnimatorHooks)}.{nameof(OnTriggerSet)}",
                    "Failed to record an animator trigger. The application is not affected.", e);
            }
        }

        public static void SetTriggerAndNotify(Animator animator, string name)
        {
            animator.SetTrigger(name);
            NotifyTriggerSet(animator, Animator.StringToHash(name));
        }

        public static void SetTriggerAndNotify(Animator animator, int nameHash)
        {
            animator.SetTrigger(nameHash);
            NotifyTriggerSet(animator, nameHash);
        }
    }
}
