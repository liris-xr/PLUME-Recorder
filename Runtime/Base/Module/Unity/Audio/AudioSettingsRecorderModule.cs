using PLUME.Base.Hooks;
using PLUME.Base.Settings;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Core.Utils;
using PLUME.Sample.Unity;
using PLUME.Sample.Unity.Settings;
using UnityEngine;
using UnityEngine.Scripting;

namespace PLUME.Base.Module.Unity.Audio
{
    /// <summary>
    /// Records the audio output configuration and project audio settings, and the volume and pause shared by the audio
    /// listeners, at the start, at keyframes and when they change: the configuration when Unity notifies it
    /// (<see cref="AudioSettings.OnAudioConfigurationChanged"/>), the listeners' volume and pause when the application
    /// sets them (<see cref="AudioListenerHooks"/>).
    /// </summary>
    [Preserve]
    public class AudioSettingsRecorderModule : FrameDataRecorderModule<NoFrameData>
    {
        private AudioRecorderModuleSettings _settings;
        private AudioSettingsUpdate _recordedSettings;
        private AudioListenerGlobalUpdate _recordedGlobals;

        protected override void OnCreate(RecorderContext ctx)
        {
            base.OnCreate(ctx);
            _settings = ctx.SettingsProvider.GetOrCreate<AudioRecorderModuleSettings>();
            Subscribe(h => AudioListenerHooks.OnGlobalsChanged += h, h => AudioListenerHooks.OnGlobalsChanged -= h,
                () => RecordGlobals(ctx));
            Subscribe<bool>(h => AudioSettings.OnAudioConfigurationChanged += h.Invoke,
                h => AudioSettings.OnAudioConfigurationChanged -= h.Invoke, _ => RecordSettings(ctx));
        }

        protected override void OnStartRecording(RecorderContext ctx)
        {
            base.OnStartRecording(ctx);
#if UNITY_EDITOR
            _settings.CopyProjectAudioSettings();
#endif
            RecordAll(ctx);
        }

        protected override void OnKeyframe(RecorderContext ctx)
        {
            base.OnKeyframe(ctx);
            RecordAll(ctx);
        }

        protected override void OnStopRecording(RecorderContext ctx)
        {
            base.OnStopRecording(ctx);
            _recordedSettings = null;
            _recordedGlobals = null;
        }

        protected override NoFrameData CollectFrameData(FrameInfo frameInfo, RecorderContext ctx) => null;

        private void RecordAll(RecorderContext ctx)
        {
            _recordedSettings = null;
            _recordedGlobals = null;
            RecordSettings(ctx);
            RecordGlobals(ctx);
        }

        private void RecordSettings(RecorderContext ctx)
        {
            var config = AudioSettings.GetConfiguration();
            var sample = new AudioSettingsUpdate
            {
                SpeakerMode = config.speakerMode.ToPayload(),
                SampleRate = config.sampleRate,
                DspBufferSize = config.dspBufferSize,
                RealVoiceCount = config.numRealVoices,
                VirtualVoiceCount = config.numVirtualVoices,
                SpatializerPluginName = AudioSettings.GetSpatializerPluginName() ?? "",
                DopplerFactor = _settings.DopplerFactor,
                RolloffScale = _settings.RolloffScale
            };
            if (sample.Equals(_recordedSettings))
                return;

            _recordedSettings = sample;
            ctx.CurrentRecord.RecordTimestampedManagedSample(sample);
        }

        private void RecordGlobals(RecorderContext ctx)
        {
            var sample = new AudioListenerGlobalUpdate { Volume = AudioListener.volume, Pause = AudioListener.pause };
            if (sample.Equals(_recordedGlobals))
                return;

            _recordedGlobals = sample;
            ctx.CurrentRecord.RecordTimestampedManagedSample(sample);
        }
    }
}
