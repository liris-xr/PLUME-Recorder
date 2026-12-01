using System;
using PLUME.Core.Hooks;
using UnityEngine;
using UnityEngine.Scripting;

namespace PLUME.Base.Hooks
{
    /// <summary>Playback commands, which the polled state cannot tell apart (e.g. a clip restarted).</summary>
    [Preserve]
    public class AudioSourceHooks : IRegisterHooksCallback
    {
        public enum Command
        {
            Play,
            Stop,
            Pause,
            UnPause
        }

        public delegate void OnCommandDelegate(AudioSource source, Command command, double delay);

        public delegate void OnOneShotPlayedDelegate(AudioSource source, AudioClip clip, float volumeScale);

        public static event OnCommandDelegate OnCommand = delegate { };
        public static event OnOneShotPlayedDelegate OnOneShotPlayed = delegate { };

        public void RegisterHooks(HooksRegistry hooksRegistry)
        {
            Register(hooksRegistry, nameof(PlayAndNotify), nameof(AudioSource.Play));
            Register(hooksRegistry, nameof(PlayDelayedAndNotify), nameof(AudioSource.PlayDelayed), typeof(float));
            Register(hooksRegistry, nameof(StopAndNotify), nameof(AudioSource.Stop));
            Register(hooksRegistry, nameof(PauseAndNotify), nameof(AudioSource.Pause));
            Register(hooksRegistry, nameof(UnPauseAndNotify), nameof(AudioSource.UnPause));
            Register(hooksRegistry, nameof(PlayOneShotAndNotify), nameof(AudioSource.PlayOneShot), typeof(AudioClip));
            Register(hooksRegistry, nameof(PlayOneShotAndNotify), nameof(AudioSource.PlayOneShot), typeof(AudioClip),
                typeof(float));
        }

        private static void Register(HooksRegistry hooksRegistry, string hookName, string targetName,
            params Type[] parameterTypes)
        {
            var hookParameterTypes = new Type[parameterTypes.Length + 1];
            hookParameterTypes[0] = typeof(AudioSource);
            parameterTypes.CopyTo(hookParameterTypes, 1);
            hooksRegistry.RegisterHook(typeof(AudioSourceHooks).GetMethod(hookName, hookParameterTypes),
                typeof(AudioSource).GetMethod(targetName, parameterTypes));
        }

        internal static void NotifyCommand(AudioSource source, Command command, double delay = 0)
        {
            try
            {
                OnCommand(source, command, delay);
            }
            catch (Exception e)
            {
                HookErrors.Report($"{nameof(AudioSourceHooks)}.{nameof(OnCommand)}",
                    "Failed to record an audio source command. The application is not affected.", e);
            }
        }

        private static void NotifyOneShotPlayed(AudioSource source, AudioClip clip, float volumeScale)
        {
            try
            {
                OnOneShotPlayed(source, clip, volumeScale);
            }
            catch (Exception e)
            {
                HookErrors.Report($"{nameof(AudioSourceHooks)}.{nameof(OnOneShotPlayed)}",
                    "Failed to record an audio one-shot. The application is not affected.", e);
            }
        }

        public static void PlayAndNotify(AudioSource source)
        {
            source.Play();
            NotifyCommand(source, Command.Play);
        }

        public static void PlayDelayedAndNotify(AudioSource source, float delay)
        {
            source.PlayDelayed(delay);
            NotifyCommand(source, Command.Play, delay);
        }

        public static void StopAndNotify(AudioSource source)
        {
            source.Stop();
            NotifyCommand(source, Command.Stop);
        }

        public static void PauseAndNotify(AudioSource source)
        {
            source.Pause();
            NotifyCommand(source, Command.Pause);
        }

        public static void UnPauseAndNotify(AudioSource source)
        {
            source.UnPause();
            NotifyCommand(source, Command.UnPause);
        }

        public static void PlayOneShotAndNotify(AudioSource source, AudioClip clip)
        {
            source.PlayOneShot(clip);
            NotifyOneShotPlayed(source, clip, 1);
        }

        public static void PlayOneShotAndNotify(AudioSource source, AudioClip clip, float volumeScale)
        {
            source.PlayOneShot(clip, volumeScale);
            NotifyOneShotPlayed(source, clip, volumeScale);
        }
    }
}
