using System;
using PLUME.Core.Hooks;
using UnityEngine.Events;
using UnityEngine.Scripting;

namespace PLUME.Base.Hooks
{
    /// <summary>Removal of every listener of an event, the recorder's own listener included.</summary>
    [Preserve]
    public class UnityEventHooks : IRegisterHooksCallback
    {
        public delegate void OnAllListenersRemovedDelegate(UnityEventBase unityEvent);

        public static event OnAllListenersRemovedDelegate OnAllListenersRemoved = delegate { };

        public void RegisterHooks(HooksRegistry hooksRegistry)
        {
            hooksRegistry.RegisterHook(typeof(UnityEventHooks).GetMethod(nameof(RemoveAllListenersAndNotify)),
                typeof(UnityEventBase).GetMethod(nameof(UnityEventBase.RemoveAllListeners)));
        }

        public static void RemoveAllListenersAndNotify(UnityEventBase unityEvent)
        {
            unityEvent.RemoveAllListeners();

            try
            {
                OnAllListenersRemoved(unityEvent);
            }
            catch (Exception e)
            {
                HookErrors.Report($"{nameof(UnityEventHooks)}.{nameof(OnAllListenersRemoved)}",
                    "Failed to record the UnityEvent after its listeners were removed. The application is not " +
                    "affected.", e);
            }
        }
    }
}
