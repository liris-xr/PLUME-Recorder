using System;
using PLUME.Core.Hooks;
using UnityEngine;
using UnityEngine.Scripting;

namespace PLUME.Base.Hooks
{
    /// <summary>
    /// Playback commands and seeks, which the polled state cannot tell apart (e.g. a clip restarted or rewound).
    /// </summary>
    [Preserve]
    public class AudioSourceHooks : IRegisterHooksCallback
    {
        public enum Command
        {
            Play,
            Stop,
            Pause,
            UnPause,

            // AudioSource.time or AudioSource.timeSamples set.
            Seek,
            PlayScheduled,
            SetScheduledStartTime,
            SetScheduledEndTime
        }

        /// <param name="time">The delay of Play in seconds, or the DSP time (AudioSettings.dspTime) of the scheduled
        /// commands. Unused by the others.</param>
        public delegate void OnCommandDelegate(AudioSource source, Command command, double time);

        public delegate void OnOneShotPlayedDelegate(AudioSource source, AudioClip clip, float volumeScale);

        public static event OnCommandDelegate OnCommand = delegate { };
        public static event OnOneShotPlayedDelegate OnOneShotPlayed = delegate { };

        /// <summary>A custom curve was set: the curves are only read then, as their getters allocate.</summary>
        public static event Action<AudioSource> OnCustomCurveSet = delegate { };

        public void RegisterHooks(HooksRegistry hooksRegistry)
        {
            Register(hooksRegistry, nameof(PlayAndNotify), nameof(AudioSource.Play));
            Register(hooksRegistry, nameof(PlayDelayedAndNotify), nameof(AudioSource.PlayDelayed), typeof(float));
            Register(hooksRegistry, nameof(StopAndNotify), nameof(AudioSource.Stop));
            Register(hooksRegistry, nameof(PauseAndNotify), nameof(AudioSource.Pause));
            Register(hooksRegistry, nameof(UnPauseAndNotify), nameof(AudioSource.UnPause));
            Register(hooksRegistry, nameof(SetTimeAndNotify), "set_" + nameof(AudioSource.time), typeof(float));
            Register(hooksRegistry, nameof(SetTimeSamplesAndNotify), "set_" + nameof(AudioSource.timeSamples),
                typeof(int));
            Register(hooksRegistry, nameof(PlayScheduledAndNotify), nameof(AudioSource.PlayScheduled),
                typeof(double));
            Register(hooksRegistry, nameof(SetScheduledStartTimeAndNotify), nameof(AudioSource.SetScheduledStartTime),
                typeof(double));
            Register(hooksRegistry, nameof(SetScheduledEndTimeAndNotify), nameof(AudioSource.SetScheduledEndTime),
                typeof(double));
            Register(hooksRegistry, nameof(SetCustomCurveAndNotify), nameof(AudioSource.SetCustomCurve),
                typeof(AudioSourceCurveType), typeof(AnimationCurve));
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

        internal static void NotifyCommand(AudioSource source, Command command, double time = 0)
        {
            try
            {
                OnCommand(source, command, time);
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
            // Pausing a source that does not play does nothing: UnPause does not start it.
            var playing = source.isPlaying;
            source.Pause();
            if (playing)
                NotifyCommand(source, Command.Pause);
        }

        public static void UnPauseAndNotify(AudioSource source)
        {
            source.UnPause();
            NotifyCommand(source, Command.UnPause);
        }

        public static void SetTimeAndNotify(AudioSource source, float time)
        {
            source.time = time;
            NotifyCommand(source, Command.Seek);
        }

        public static void SetTimeSamplesAndNotify(AudioSource source, int timeSamples)
        {
            source.timeSamples = timeSamples;
            NotifyCommand(source, Command.Seek);
        }

        public static void PlayScheduledAndNotify(AudioSource source, double time)
        {
            source.PlayScheduled(time);
            NotifyCommand(source, Command.PlayScheduled, time);
        }

        public static void SetScheduledStartTimeAndNotify(AudioSource source, double time)
        {
            source.SetScheduledStartTime(time);
            NotifyCommand(source, Command.SetScheduledStartTime, time);
        }

        public static void SetScheduledEndTimeAndNotify(AudioSource source, double time)
        {
            source.SetScheduledEndTime(time);
            NotifyCommand(source, Command.SetScheduledEndTime, time);
        }

        public static void SetCustomCurveAndNotify(AudioSource source, AudioSourceCurveType type, AnimationCurve curve)
        {
            source.SetCustomCurve(type, curve);
            try
            {
                OnCustomCurveSet(source);
            }
            catch (Exception e)
            {
                HookErrors.Report($"{nameof(AudioSourceHooks)}.{nameof(OnCustomCurveSet)}",
                    "Failed to record an audio source curve. The application is not affected.", e);
            }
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
