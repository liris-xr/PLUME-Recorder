using System;
using PLUME.Core.Hooks;
using UnityEngine.Scripting;

namespace PLUME.Base.Hooks
{
    /// <summary>Changes of the state shared by every audio listener: AudioListener.volume and AudioListener.pause.</summary>
    [Preserve]
    public class AudioListenerHooks : IRegisterHooksCallback
    {
        public static event Action OnGlobalsChanged = delegate { };

        public void RegisterHooks(HooksRegistry hooksRegistry)
        {
            hooksRegistry.RegisterChangeNotifications("UnityEngine.AudioListener",
                typeof(AudioListenerHooks).GetMethod(nameof(NotifyGlobalsChanged)));
        }

        public static void NotifyGlobalsChanged()
        {
            try
            {
                OnGlobalsChanged();
            }
            catch (Exception e)
            {
                HookErrors.Report($"{nameof(AudioListenerHooks)}.{nameof(OnGlobalsChanged)}",
                    "Failed to record an audio listener volume or pause change. The application is not affected.", e);
            }
        }
    }
}
