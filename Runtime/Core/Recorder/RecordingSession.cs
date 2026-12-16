using System;
using System.Threading.Tasks;
using PLUME.Core.Recorder.Module;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Core.Recorder.Writer;
using PLUME.Core.Scripts;
using PLUME.Sample.Unity.Settings;
using Unity.Collections;
using UnityEngine;
using static PLUME.Core.Utils.SampleUtils;

namespace PLUME.Core.Recorder
{
    /// <summary>
    /// One record, from its start to its end: the record and its clock, the thread writing it to its output, and the
    /// recorder state reset for it. Created for a single record and discarded once ended: ending it, however late,
    /// never affects the record started next.
    /// </summary>
    internal sealed class RecordingSession
    {
        // The stages ending the record. A stop and an abort run the same ones, in the same order, each once: the
        // producers stop (after the final frame), the frame serializer drains, the modules stop, the writer drains,
        // then the output is closed and the record released.
        private enum Stage
        {
            Recording,
            ProducersStopped,
            ModulesStopped,
            Ended
        }

        private readonly RecorderContext _ctx;
        private readonly Record _record;
        private readonly Func<Record, IDataWriter> _createOutput;
        private readonly FrameRecorderModule _frameRecorderModule;
        private DataDispatcher _dispatcher;

        // On the main thread only: a stop resumes there, between an abort and a start, never during them. Until ended,
        // this session is the recorder's current one, the only one touching the context and the modules.
        private Stage _stage;
        private Task _stop;

        /// <param name="createOutput">Creates the output the record is written to, e.g. its file.</param>
        internal RecordingSession(RecorderContext ctx, RecordMetadata metadata, Func<Record, IDataWriter> createOutput)
        {
            _ctx = ctx;
            _record = new Record(new Clock(), metadata, Allocator.Persistent);
            _createOutput = createOutput;
            ctx.TryGetRecorderModule(out _frameRecorderModule);
        }

        /// <summary>Starts recording: from now on, the modules record into this session's record.</summary>
        /// <exception cref="Exception">The record could not start, e.g. its output could not be created. The session
        /// is ended and the recorder stopped.</exception>
        internal void Start()
        {
            // Each record has its own health and gets back the modules disabled during the previous one.
            ErrorReporter.Reset(new RecordingHealth(_record));
            _ctx.Faults.ResetForNewRecording();
            ApplicationPauseDetector.EnsureExists();

            _ctx.CurrentRecord = _record;
            _ctx.Status = RecorderStatus.Recording;

            try
            {
                // Record the metadata first
                _record.RecordTimelessManagedSample(_record.Metadata.ToPayload());
                // Record the application settings (ie. graphics settings, quality settings, etc.)
                RecordApplicationGlobalSettings(_record);

                _dispatcher = new DataDispatcher(_record, _createOutput(_record));
            }
            catch
            {
                // No module is recording yet: roll back to a clean stopped state and let the caller know.
                Release();
                throw;
            }

            ApplicationPauseDetector.Paused += OnApplicationPaused;
            _ctx.CallModules(nameof(IRecorderModule.StartRecording), (module, ctx) => module.StartRecording(ctx));
            _record.InternalClock.Start();
        }

        private void RecordApplicationGlobalSettings(Record record)
        {
            var graphicsSettingsSample = new GraphicsSettings
            {
                DefaultRenderPipelineAsset =
                    _ctx.GetAssetIdentifierPayload(UnityEngine.Rendering.GraphicsSettings.defaultRenderPipeline),
                ColorSpace = QualitySettings.activeColorSpace.ToPayload()
            };

            var audioSettingsSample = new AudioSettingsUpdate
            {
                SpeakerMode = AudioSettings.speakerMode.ToPayload(),
                SpatializerPluginName = AudioSettings.GetSpatializerPluginName()
            };

            record.RecordTimelessManagedSample(graphicsSettingsSample);
            record.RecordTimelessManagedSample(audioSettingsSample);
        }

        /// <summary>
        /// Ends the record once everything recorded is written, waiting for the threads without blocking. A stop during
        /// a stop waits for the same end.
        /// </summary>
        internal Task StopAsync()
        {
            if (_stage == Stage.Ended)
                return Task.CompletedTask;

            return _stop ??= StopStagesAsync();
        }

        private async Task StopStagesAsync()
        {
            try
            {
                StopProducers();
                if (_frameRecorderModule != null)
                    await _frameRecorderModule.CompleteSerializationAsync();
                StopModules();
                await _dispatcher.StopAsync();
            }
            finally
            {
                // Releases the record: after the stages a failure skipped if any, after none if aborted meanwhile.
                Abort();
            }
        }

        /// <summary>
        /// Ends the record at once, e.g. when the application quits: runs the stages not run yet, a stop in progress
        /// included, blocking on the threads where a stop waits for them.
        /// </summary>
        internal void Abort()
        {
            if (_stage == Stage.Ended)
                return;

            try
            {
                StopProducers();
                _frameRecorderModule?.CompleteSerialization();
                StopModules();
            }
            finally
            {
                // The record is released below: the writer thread must not be writing it anymore.
                try
                {
                    _dispatcher.Stop();
                }
                finally
                {
                    Release();
                }
            }
        }

        // The changes since the last frame are recorded, then nothing more: the hooks and the frame loop stop
        // recording.
        private void StopProducers()
        {
            if (_stage >= Stage.ProducersStopped)
                return;

            _stage = Stage.ProducersStopped;
            _frameRecorderModule?.PushFinalFrame();
            _record.InternalClock.Stop();
            _ctx.Status = RecorderStatus.Stopping;
        }

        private void StopModules()
        {
            if (_stage >= Stage.ModulesStopped)
                return;

            _stage = Stage.ModulesStopped;
            _ctx.CallModules(nameof(IRecorderModule.StopRecording), (module, ctx) => module.StopRecording(ctx));
        }

        // Whatever happened before: the recorder never stays stuck stopping nor leaks the record's native memory.
        private void Release()
        {
            _stage = Stage.Ended;
            // After the output closed: the summary tells whether the record was closed cleanly.
            ErrorReporter.Health.LogSummary();
            ApplicationPauseDetector.Paused -= OnApplicationPaused;
            _ctx.Status = RecorderStatus.Stopped;
            _ctx.CurrentRecord = null;
            _record.Dispose();
            _ctx.SafeRefProvider.Clear();
            ApplicationPauseDetector.Destroy();
        }

        /// <summary>
        /// Writes everything recorded and flushes the output: the application may be killed while paused.
        /// </summary>
        internal void OnApplicationPaused() => _dispatcher.OnApplicationPaused();
    }
}
