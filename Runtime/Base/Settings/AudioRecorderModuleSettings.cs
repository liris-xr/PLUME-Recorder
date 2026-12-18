using System;
using System.IO;
using PLUME.Core.Settings;
using UnityEngine;
using UnityEngine.Serialization;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace PLUME.Base.Settings
{
    [Serializable]
    public class AudioRecorderModuleSettings : RecorderModuleSettings
    {
        /// <summary>
        /// Whether the raw listener mix is recorded in a WAV file next to the record. The audio is otherwise recorded
        /// parametrically only (audio sources, listeners and settings), which replays every clip an audio source
        /// plays. The raw mix is the fallback for the audio no audio source plays: procedural audio
        /// (OnAudioFilterRead, AudioClip.Create), microphone or voice chat, VideoPlayer audio and audio middleware
        /// (FMOD, Wwise).
        /// </summary>
        public bool RecordListenerMix => recordListenerMix;

        public bool LogSilenceInsertion => logSilenceInsertion;

        /// <summary>The project's Doppler factor (Project Settings > Audio), which players cannot read.</summary>
        public float DopplerFactor => dopplerFactor;

        /// <summary>The project's rolloff scale (Project Settings > Audio), which players cannot read.</summary>
        public float RolloffScale => rolloffScale;

        [SerializeField]
        [FormerlySerializedAs("enabled")]
        [Tooltip("If true, also records the raw audio mix heard by the listener in a WAV file, for the audio no " +
                 "audio source plays: procedural audio, microphone or voice chat, VideoPlayer audio, FMOD or Wwise. " +
                 "The audio sources are always recorded parametrically.")]
        private bool recordListenerMix;

        [SerializeField] [Tooltip("If true, silence insertion in WAV will be logged.")]
        private bool logSilenceInsertion;

        // Copied from the project settings before each player build and recording in the editor (see
        // CopyProjectAudioSettings): players cannot read them.
        [SerializeField] [HideInInspector] private float dopplerFactor = 1;
        [SerializeField] [HideInInspector] private float rolloffScale = 1;

#if UNITY_EDITOR
        /// <summary>Copies the project's Doppler factor and rolloff scale, saved if this is an asset.</summary>
        internal void CopyProjectAudioSettings()
        {
            var audioManager = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/AudioManager.asset");
            var serialized = audioManager.Length > 0 ? new SerializedObject(audioManager[0]) : null;
            var doppler = serialized?.FindProperty("Doppler Factor");
            var rolloff = serialized?.FindProperty("Rolloff Scale");
            if (doppler == null || rolloff == null)
            {
                Debug.LogWarning("[PLUME] The project's Doppler factor and rolloff scale could not be read: the " +
                                 "last ones copied are recorded.");
                return;
            }

            if (dopplerFactor.Equals(doppler.floatValue) && rolloffScale.Equals(rolloff.floatValue))
                return;

            dopplerFactor = doppler.floatValue;
            rolloffScale = rolloff.floatValue;
            if (!EditorUtility.IsPersistent(this))
                return;

            EditorUtility.SetDirty(this);
            AssetDatabase.SaveAssetIfDirty(this);
        }
#endif

        internal override string GetSettingsFileName()
        {
            return "AudioRecorderModuleSettings";
        }

        internal override string GetSettingsWindowPath()
        {
            return Path.Join(base.GetSettingsWindowPath(), "Audio Recorder");
        }
    }
}
