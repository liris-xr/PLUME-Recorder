using System;
using System.Collections.Generic;
using PLUME.Base.Hooks;
using PLUME.Base.Module.Unity.Common;
using PLUME.Core.Recorder;
using PLUME.Sample.Unity;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Scripting;
using static PLUME.Core.Utils.SampleUtils;
using AudioRolloffMode = UnityEngine.AudioRolloffMode;
using AudioVelocityUpdateMode = UnityEngine.AudioVelocityUpdateMode;

namespace PLUME.Base.Module.Unity.Audio
{
    /// <summary>
    /// Records the audio sources' settings, playback state, commands and seeks, and where the playing or paused clips
    /// are at each keyframe, so that a replay plays the same clips with the same parameters without the raw audio.
    /// </summary>
    [Preserve]
    public class AudioSourceRecorderModule : PolledComponentRecorderModule<AudioSource,
        AudioSourceRecorderModule.State, AudioSourceCreate, AudioSourceDestroy, AudioSourceUpdate, AudioSourceEvent>
    {
        public struct State
        {
            public bool Enabled;
            public AudioClip Clip;
            public AudioMixerGroup MixerGroup;
            public bool IsPlaying;
            public bool PlayOnAwake;
            public bool Mute;
            public bool BypassEffects;
            public bool BypassListenerEffects;
            public bool BypassReverbZones;
            public bool IgnoreListenerVolume;
            public bool IgnoreListenerPause;
            public bool Spatialize;
            public bool SpatializePostEffects;
            public int Priority;
            public float Volume;
            public float Pitch;
            public float StereoPan;
            public float DopplerLevel;
            public AudioVelocityUpdateMode VelocityUpdateMode;
            public bool Loop;
            public AudioRolloffMode RolloffMode;
            public float MinDistance;
            public float MaxDistance;

            public AudioSource Source;
            public float SpatialBlendValue;
            public float ReverbZoneMixValue;
            public float SpreadValue;

            // Last recorded, compared by value: their getters allocate copies.
            public AnimationCurve SpatialBlend;
            public AnimationCurve ReverbZoneMix;
            public AnimationCurve Spread;
            public AnimationCurve VolumeRolloff;
        }

        protected override bool PollOnlyChanged => true;

        // The sources whose custom curves were set since their last poll.
        private readonly HashSet<AudioSource> _curvesSet = new();

        // The sources paused and not played, stopped or unpaused since. A source not playing otherwise has the position
        // last set (a clip that ended keeps it), where its next play starts: not where it is paused.
        private readonly HashSet<AudioSource> _paused = new();

        protected override void OnCreate(RecorderContext ctx)
        {
            base.OnCreate(ctx);

            Subscribe<AudioSource, AudioSourceHooks.Command, double>(
                h => AudioSourceHooks.OnCommand += h.Invoke, h => AudioSourceHooks.OnCommand -= h.Invoke,
                (source, command, time) => OnCommand(source, command, time, ctx));
            Subscribe<AudioSource>(
                h => AudioSourceHooks.OnCustomCurveSet += h, h => AudioSourceHooks.OnCustomCurveSet -= h,
                source =>
                {
                    _curvesSet.Add(source);
                    ChangeHooks.NotifyChanged(source);
                });
            Subscribe<AudioSource, AudioClip, float>(
                h => AudioSourceHooks.OnOneShotPlayed += h.Invoke, h => AudioSourceHooks.OnOneShotPlayed -= h.Invoke,
                (source, clip, volumeScale) => AddEvent(source,
                    new AudioSourceEvent
                    {
                        PlayOneShot = new AudioSourceEvent.Types.PlayOneShot
                            { Clip = ctx.GetAssetIdentifierPayload(clip), VolumeScale = volumeScale }
                    }, ctx));
        }

        protected override void OnStopRecording(RecorderContext ctx)
        {
            base.OnStopRecording(ctx);
            _curvesSet.Clear();
            _paused.Clear();
        }

        private void OnCommand(AudioSource source, AudioSourceHooks.Command command, double time,
            RecorderContext ctx)
        {
            if (command == AudioSourceHooks.Command.Pause)
                _paused.Add(source);
            else if (command is AudioSourceHooks.Command.Play or AudioSourceHooks.Command.PlayScheduled or
                     AudioSourceHooks.Command.Stop or AudioSourceHooks.Command.UnPause)
                _paused.Remove(source);

            var sample = new AudioSourceEvent();
            // The scheduled commands take effect this long after the event, on the record clock.
            var scheduledDelay = time - AudioSettings.dspTime;
            switch (command)
            {
                case AudioSourceHooks.Command.Play:
                    sample.Play = new AudioSourceEvent.Types.Play { Delay = time };
                    break;
                case AudioSourceHooks.Command.Seek:
                    sample.Seek = new AudioSourceEvent.Types.Seek { TimeSamples = source.timeSamples };
                    break;
                case AudioSourceHooks.Command.PlayScheduled:
                    sample.PlayScheduled = new AudioSourceEvent.Types.PlayScheduled
                        { DspTime = time, Delay = scheduledDelay };
                    break;
                case AudioSourceHooks.Command.SetScheduledStartTime:
                    sample.SetScheduledStartTime = new AudioSourceEvent.Types.SetScheduledStartTime
                        { DspTime = time, Delay = scheduledDelay };
                    break;
                case AudioSourceHooks.Command.SetScheduledEndTime:
                    sample.SetScheduledEndTime = new AudioSourceEvent.Types.SetScheduledEndTime
                        { DspTime = time, Delay = scheduledDelay };
                    break;
                case AudioSourceHooks.Command.Stop:
                    sample.Stop = new AudioSourceEvent.Types.Stop();
                    break;
                case AudioSourceHooks.Command.Pause:
                    sample.Pause = new AudioSourceEvent.Types.Pause();
                    break;
                case AudioSourceHooks.Command.UnPause:
                    sample.UnPause = new AudioSourceEvent.Types.UnPause();
                    break;
            }

            AddEvent(source, sample, ctx);
            ChangeHooks.NotifyChanged(source);
        }

        private void AddEvent(AudioSource source, AudioSourceEvent sample, RecorderContext ctx)
        {
            if (!TryGetRecorded(source, ctx, out _))
                return;

            sample.Component = ctx.GetComponentIdentifierPayload(source);
            AddEventSample(sample);
        }

        // A clip reaching its end stops the source without notification.
        protected override bool ChangedWithoutNotification(AudioSource source, in State recorded) =>
            source.isPlaying != recorded.IsPlaying;

        protected override AudioSourceCreate CreateCreateSample(ComponentIdentifier id) => new() { Component = id };

        protected override AudioSourceDestroy CreateDestroySample(ComponentIdentifier id) => new() { Component = id };

        protected override AudioSourceUpdate CreateUpdateSample(ComponentIdentifier id) => new() { Component = id };

        protected override State ReadState(AudioSource source) => new()
        {
            Enabled = source.enabled,
            Clip = source.clip,
            MixerGroup = source.outputAudioMixerGroup,
            IsPlaying = source.isPlaying,
            PlayOnAwake = source.playOnAwake,
            Mute = source.mute,
            BypassEffects = source.bypassEffects,
            BypassListenerEffects = source.bypassListenerEffects,
            BypassReverbZones = source.bypassReverbZones,
            IgnoreListenerVolume = source.ignoreListenerVolume,
            IgnoreListenerPause = source.ignoreListenerPause,
            Spatialize = source.spatialize,
            SpatializePostEffects = source.spatializePostEffects,
            Priority = source.priority,
            Volume = source.volume,
            Pitch = source.pitch,
            StereoPan = source.panStereo,
            DopplerLevel = source.dopplerLevel,
            VelocityUpdateMode = source.velocityUpdateMode,
            Loop = source.loop,
            RolloffMode = source.rolloffMode,
            MinDistance = source.minDistance,
            MaxDistance = source.maxDistance,
            Source = source,
            SpatialBlendValue = source.spatialBlend,
            ReverbZoneMixValue = source.reverbZoneMix,
            SpreadValue = source.spread
        };

        protected override void WriteChanges(bool full, ref State r, in State c, UpdateSampleBuilder sample,
            RecorderContext ctx)
        {
            if (StateDiff.Take(full, ref r.Enabled, c.Enabled))
                sample.Get().Enabled = c.Enabled;
            if (StateDiff.Take(full, ref r.Clip, c.Clip))
                sample.Get().AudioClip = ctx.GetAssetIdentifierPayload(c.Clip);
            if (StateDiff.Take(full, ref r.MixerGroup, c.MixerGroup))
                sample.Get().AudioMixerGroup = ctx.GetAssetIdentifierPayload(c.MixerGroup);
            if (StateDiff.Take(full, ref r.IsPlaying, c.IsPlaying))
                sample.Get().IsPlaying = c.IsPlaying;
            // Only in full updates (keyframes, creation), for a replay starting there: it changes every frame. Also
            // when paused.
            if (full && (c.IsPlaying || _paused.Contains(c.Source)))
                sample.Get().TimeSamples = c.Source.timeSamples;
            if (StateDiff.Take(full, ref r.PlayOnAwake, c.PlayOnAwake))
                sample.Get().PlayOnAwake = c.PlayOnAwake;
            if (StateDiff.Take(full, ref r.Mute, c.Mute))
                sample.Get().Mute = c.Mute;
            if (StateDiff.Take(full, ref r.BypassEffects, c.BypassEffects))
                sample.Get().BypassEffects = c.BypassEffects;
            if (StateDiff.Take(full, ref r.BypassListenerEffects, c.BypassListenerEffects))
                sample.Get().BypassListenerEffects = c.BypassListenerEffects;
            if (StateDiff.Take(full, ref r.BypassReverbZones, c.BypassReverbZones))
                sample.Get().BypassReverbZones = c.BypassReverbZones;
            if (StateDiff.Take(full, ref r.IgnoreListenerVolume, c.IgnoreListenerVolume))
                sample.Get().IgnoreListenerVolume = c.IgnoreListenerVolume;
            if (StateDiff.Take(full, ref r.IgnoreListenerPause, c.IgnoreListenerPause))
                sample.Get().IgnoreListenerPause = c.IgnoreListenerPause;
            if (StateDiff.Take(full, ref r.Spatialize, c.Spatialize))
                sample.Get().Spatialize = c.Spatialize;
            if (StateDiff.Take(full, ref r.SpatializePostEffects, c.SpatializePostEffects))
                sample.Get().SpatializePostEffects = c.SpatializePostEffects;
            if (StateDiff.Take(full, ref r.Priority, c.Priority))
                sample.Get().Priority = c.Priority;
            if (StateDiff.Take(full, ref r.Volume, c.Volume))
                sample.Get().Volume = c.Volume;
            if (StateDiff.Take(full, ref r.Pitch, c.Pitch))
                sample.Get().Pitch = c.Pitch;
            if (StateDiff.Take(full, ref r.StereoPan, c.StereoPan))
                sample.Get().StereoPan = c.StereoPan;
            if (StateDiff.Take(full, ref r.DopplerLevel, c.DopplerLevel))
                sample.Get().DopplerLevel = c.DopplerLevel;
            if (StateDiff.Take(full, ref r.VelocityUpdateMode, c.VelocityUpdateMode))
                sample.Get().VelocityUpdateMode = c.VelocityUpdateMode.ToPayload();
            if (StateDiff.Take(full, ref r.Loop, c.Loop))
                sample.Get().Loop = c.Loop;
            if (StateDiff.Take(full, ref r.RolloffMode, c.RolloffMode))
                sample.Get().RolloffMode = c.RolloffMode.ToPayload();
            if (StateDiff.Take(full, ref r.MinDistance, c.MinDistance))
                sample.Get().MinDistance = c.MinDistance;
            if (StateDiff.Take(full, ref r.MaxDistance, c.MaxDistance))
                sample.Get().MaxDistance = c.MaxDistance;

            // The curves are only read when set or when their value changed (e.g. animated): their getters allocate.
            var curvesChanged = StateDiff.Take(full, ref r.SpatialBlendValue, c.SpatialBlendValue) |
                                StateDiff.Take(full, ref r.ReverbZoneMixValue, c.ReverbZoneMixValue) |
                                StateDiff.Take(full, ref r.SpreadValue, c.SpreadValue) |
                                _curvesSet.Remove(c.Source);
            if (!full && !curvesChanged)
                return;

            WriteCurve(full, ref r.SpatialBlend, c.Source.GetCustomCurve(AudioSourceCurveType.SpatialBlend),
                curve => sample.Get().SpatialBlend = curve);
            WriteCurve(full, ref r.ReverbZoneMix, c.Source.GetCustomCurve(AudioSourceCurveType.ReverbZoneMix),
                curve => sample.Get().ReverbZoneMix = curve);
            WriteCurve(full, ref r.Spread, c.Source.GetCustomCurve(AudioSourceCurveType.Spread),
                curve => sample.Get().Spread = curve);
            WriteCurve(full, ref r.VolumeRolloff, c.Source.GetCustomCurve(AudioSourceCurveType.CustomRolloff),
                curve => sample.Get().VolumeRolloff = curve);
        }

        private static void WriteCurve(bool full, ref AnimationCurve recorded, AnimationCurve current,
            Action<Sample.Common.AnimationCurve> write)
        {
            if (!full && current.Equals(recorded))
                return;

            recorded = current;
            write(current.ToPayload());
        }
    }
}
