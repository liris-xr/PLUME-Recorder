using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using NAudio.Wave;
using PLUME.Base.Hooks;
using PLUME.Base.Settings;
using PLUME.Core;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module;
using UnityEngine;
using UnityEngine.Scripting;
using Logger = PLUME.Core.Logger;
using Object = UnityEngine.Object;

namespace PLUME.Base.Module.Unity.Audio
{
    [Preserve]
    public class AudioRecorderModule : RecorderModule
    {
        private WaveFileWriter _audioFileWriter;

        // One per audio listener: only the active listener receives the audio mix.
        private readonly List<AudioListenerRecorderScript> _recorderScripts = new();

        private int _channelCount;
        private int _outputSampleRate;
        private const double TriggerAudioSyncThresholdSeconds = 0.01; // in seconds

        private Thread _audioRecordingThread;

        private AudioRecorderModuleSettings _settings;

        private readonly BlockingCollection<AudioSamples> _audioSamplesQueue = new(new ConcurrentQueue<AudioSamples>());

        protected override void OnCreate(RecorderContext ctx)
        {
            base.OnCreate(ctx);
            _settings = ctx.SettingsProvider.GetOrCreate<AudioRecorderModuleSettings>();
            Subscribe<UnityEngine.GameObject, Component>(
                h => GameObjectHooks.OnComponentAdded += h.Invoke, h => GameObjectHooks.OnComponentAdded -= h.Invoke,
                (_, component) =>
                {
                    if (component is AudioListener listener && _audioFileWriter != null)
                        AttachRecorderScript(listener, ctx);
                });
        }

        protected override void OnStartRecording(RecorderContext ctx)
        {
            base.OnStartRecording(ctx);

            if (!_settings.Enabled)
            {
                Logger.Log("Audio recording is disabled in the settings. No audio recording will be performed.");
                return;
            }

            StartRecordingAudio(ctx);
        }

        protected override void OnStopRecording(RecorderContext ctx)
        {
            base.OnStopRecording(ctx);
            // Unconditional: start may have failed midway, leaving any subset of the audio state behind.
            StopRecordingAudio();
        }

        private void StartRecordingAudio(RecorderContext ctx)
        {
            var audioFilePath = ctx.CurrentRecord.Metadata.GetFilePath(Application.persistentDataPath, ".wav");

            var directoryPath = Path.GetDirectoryName(audioFilePath);

            if (directoryPath != null && !Directory.Exists(directoryPath))
            {
                Directory.CreateDirectory(directoryPath);
            }

            _channelCount = GetChannelCount(AudioSettings.speakerMode);
            _outputSampleRate = AudioSettings.outputSampleRate;
            var waveFormat = new WaveFormat(_outputSampleRate, _channelCount);
            _audioFileWriter = new WaveFileWriter(audioFilePath, waveFormat);

            // Inactive listeners too: the audio follows the listener the application enables.
            foreach (var listener in Object.FindObjectsByType<AudioListener>(FindObjectsInactive.Include,
                         FindObjectsSortMode.None))
                AttachRecorderScript(listener, ctx);

            var audioRecordingThread = new Thread(() => RecordAudioLoop(ctx))
            {
                Name = "AudioRecordingThread"
            };
            audioRecordingThread.Start();
            // Assigned only once started: joining a thread that never started throws.
            _audioRecordingThread = audioRecordingThread;
        }

        private void AttachRecorderScript(AudioListener listener, RecorderContext ctx)
        {
            // A listener added again to its game object keeps the script.
            if (listener.TryGetComponent<AudioListenerRecorderScript>(out _))
                return;

            var recorderScript = listener.gameObject.AddComponent<AudioListenerRecorderScript>();
            recorderScript.Context = ctx;
            recorderScript.OnNewAudioSamples += OnNewAudioSamples;
            _recorderScripts.Add(recorderScript);
        }

        private void StopRecordingAudio()
        {
            // Unsubscribe first so the audio thread stops feeding the queue the recording thread is draining.
            // 'is not null': a component destroyed with its GameObject compares == null but still holds the handler.
            foreach (var recorderScript in _recorderScripts)
            {
                if (recorderScript is not null)
                    recorderScript.OnNewAudioSamples -= OnNewAudioSamples;
            }

            try
            {
                _audioRecordingThread?.Join();
            }
            finally
            {
                try
                {
                    _audioFileWriter?.Dispose();
                }
                finally
                {
                    while (_audioSamplesQueue.TryTake(out _))
                    {
                    }

                    _audioRecordingThread = null;
                    _audioFileWriter = null;

                    foreach (var recorderScript in _recorderScripts)
                    {
                        if (recorderScript != null)
                            Object.Destroy(recorderScript);
                    }

                    _recorderScripts.Clear();
                }
            }
        }

        private void RecordAudioLoop(RecorderContext ctx)
        {
            var syncThresholdFrames = (long)(TriggerAudioSyncThresholdSeconds * _outputSampleRate);

            while (ctx.IsRecording || _audioSamplesQueue.Count > 0)
            {
                if (!_audioSamplesQueue.TryTake(out var audioSamples, 100)) continue;
                // Samples that fail to be written are lost, but the thread must survive to write the rest.
                try
                {
                    var frameCount = audioSamples.Samples.Length / audioSamples.ChannelCount;
                    // Timestamped when received, at the end of the chunk.
                    var startFrame = (long)Math.Round(audioSamples.Timestamp / 1_000_000_000.0 * _outputSampleRate) -
                                     frameCount;
                    var writtenFrames = _audioFileWriter.Length / _audioFileWriter.WaveFormat.BlockAlign;

                    var aligned = AlignChunk(audioSamples.Samples, audioSamples.ChannelCount, _channelCount,
                        startFrame - writtenFrames, syncThresholdFrames);
                    _audioFileWriter.WriteSamples(aligned, 0, aligned.Length);

                    if (_settings.LogSilenceInsertion && startFrame - writtenFrames > syncThresholdFrames)
                    {
                        Logger.Log(
                            $"Inserted {(startFrame - writtenFrames) * 1000.0 / _outputSampleRate}ms of silence to audio recording to sync with recorder time.");
                    }
                }
                catch (Exception e)
                {
                    ErrorReporter.Report($"{nameof(AudioRecorderModule)}.{nameof(RecordAudioLoop)}",
                        "Failed to write audio samples. Those samples are lost, audio recording continues.", e);
                }
            }
        }

        /// <summary>
        /// Returns the interleaved samples to append to the file for a chunk starting <paramref name="gapFrames"/>
        /// frames after the end of the file: a gap is filled with silence and an overlap is trimmed, beyond a
        /// threshold absorbing the audio thread's jitter. The chunk is mixed to the file's channel count: each
        /// output channel takes the input channel it maps to, or the average of the input channels mapping to it.
        /// </summary>
        internal static float[] AlignChunk(float[] samples, int channelCount, int outputChannelCount, long gapFrames,
            long syncThresholdFrames)
        {
            var frameCount = samples.Length / channelCount;
            var silenceFrames = gapFrames > syncThresholdFrames ? gapFrames : 0;
            var skippedFrames = gapFrames < -syncThresholdFrames ? Math.Min(-gapFrames, frameCount) : 0;
            var output = new float[(silenceFrames + frameCount - skippedFrames) * outputChannelCount];

            var o = silenceFrames * outputChannelCount;
            for (var i = skippedFrames * channelCount; i < samples.Length; i += channelCount)
            {
                for (var c = 0; c < outputChannelCount; c++, o++)
                {
                    if (channelCount <= outputChannelCount)
                    {
                        output[o] = samples[i + c % channelCount];
                        continue;
                    }

                    var sum = 0f;
                    var count = 0;
                    for (var k = c; k < channelCount; k += outputChannelCount, count++)
                        sum += samples[i + k];
                    output[o] = sum / count;
                }
            }

            return output;
        }

        private void OnNewAudioSamples(AudioSamples audioSamples)
        {
            _audioSamplesQueue.Add(audioSamples);
        }

        private static int GetChannelCount(AudioSpeakerMode speakerMode)
        {
            // ReSharper disable once SwitchExpressionHandlesSomeKnownEnumValuesWithExceptionInDefault
            return speakerMode switch
            {
                AudioSpeakerMode.Mono => 1,
                AudioSpeakerMode.Stereo => 2,
                AudioSpeakerMode.Quad => 4,
                AudioSpeakerMode.Surround => 5,
                AudioSpeakerMode.Mode5point1 => 6,
                AudioSpeakerMode.Mode7point1 => 8,
                AudioSpeakerMode.Prologic => 2,
                _ => throw new ArgumentOutOfRangeException()
            };
        }
    }
}
