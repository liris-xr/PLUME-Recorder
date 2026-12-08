using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Google.Protobuf;
using PLUME.Core.Object.SafeRef;
using PLUME.Core.Recorder.Module;
using PLUME.Core.Recorder.Writer;
using PLUME.Core.Settings;
using PLUME.Sample;
using PLUME.Sample.Common;
using ProtoBurst;
using UnityEngine;
using UnityEngine.Pool;

namespace PLUME.Core.Recorder
{
    /// <summary>
    /// The main class of the PLUME recorder. It is responsible for managing the recording process (start/stop) and the recorder modules.
    /// It is a singleton and should be accessed through the <see cref="Instance"/> property. The instance is created automatically
    /// after the assemblies are loaded by the application.
    /// </summary>
    public sealed partial class PlumeRecorder : IDisposable
    {
        private readonly RecorderContext _context;
        private readonly Func<Record, IDataWriter> _createOutput;
        // The current record's, or the last one's once ended.
        private RecordingSession _session;
        private bool _wantsToQuit;

        private PlumeRecorder(RecorderContext ctx, Func<Record, IDataWriter> createOutput)
        {
            _context = ctx;
            _createOutput = createOutput;
        }

        /// <summary>
        /// Starts the recording process. If the recorder is already recording, throw a <see cref="InvalidOperationException"/> exception.
        /// </summary>
        /// <exception cref="InvalidOperationException"></exception>
        private void StartRecordingInternal(string name, string extraMetadata = "")
        {
            if (_context.Status is RecorderStatus.Stopping)
                throw new InvalidOperationException(
                    "Recorder is stopping. You cannot start it again until it is stopped.");

            if (_context.Status is RecorderStatus.Recording)
                throw new InvalidOperationException("Recorder is already recording.");

            _session = new RecordingSession(_context, new RecordMetadata(name, extraMetadata, DateTime.UtcNow),
                _createOutput);
            _session.Start();

            Logger.Log("Recorder started.");
        }

        /// <summary>
        /// Stops the recording process. If the recorder is not recording, throw a <see cref="InvalidOperationException"/> exception.
        /// The record ends once everything recorded is written, see <see cref="RecordingSession.StopAsync"/>.
        /// </summary>
        /// <exception cref="InvalidOperationException">Thrown if called when the recorder is not recording.</exception>
        private async Task StopRecordingInternal()
        {
            if (_context.Status is RecorderStatus.Stopping)
                throw new InvalidOperationException("Recorder is already stopping.");

            if (_context.Status is not RecorderStatus.Recording)
                throw new InvalidOperationException("Recorder is not recording.");

            Logger.Log("Stopping recorder...");
            await _session.StopAsync();
            Logger.Log("Recorder stopped.");
        }

        private void ForceStopRecordingInternal()
        {
            if (_context.Status is RecorderStatus.Stopped)
                throw new InvalidOperationException("Recorder is already stopped.");

            Logger.Log("Force stopping recorder...");
            var stopwatch = Stopwatch.StartNew();
            _session.Abort();
            stopwatch.Stop();
            Logger.Log("Recorder force stopped after " + stopwatch.ElapsedMilliseconds + "ms.");
        }

        /// <summary>
        /// The safe ref provider of the recorder, the single source of object identity in a record.
        /// </summary>
        internal static SafeRefProvider CurrentSafeRefProvider => Instance?._context.SafeRefProvider;

        /// <summary>The record being recorded, if any.</summary>
        internal static Record CurrentRecord => Instance?._context.CurrentRecord;

        private void RecordTimestampedManagedSampleInternal(IMessage sample) =>
            GetRecordOrThrow().RecordTimestampedManagedSample(sample);

        private void RecordTimestampedSampleInternal<T>(T msg) where T : unmanaged, IProtoBurstMessage =>
            GetRecordOrThrow().RecordTimestampedSample(msg);

        private void RecordTimelessManagedSampleInternal(IMessage msg) =>
            GetRecordOrThrow().RecordTimelessManagedSample(msg);

        private void RecordTimelessSampleInternal<T>(T msg) where T : unmanaged, IProtoBurstMessage =>
            GetRecordOrThrow().RecordTimelessSample(msg);

        private void RecordMarkerInternal(string label) =>
            GetRecordOrThrow().RecordTimestampedManagedSample(new Marker { Label = label });

        private bool OnApplicationWantsToQuit()
        {
            if (Application.isEditor)
                return true;

            if (_context.Status is RecorderStatus.Stopped)
                return true;

            if (_context.Status is RecorderStatus.Recording)
            {
                var stopTask = StopRecordingInternal();
                // Unlike UniTask.Forget(), an unawaited Task swallows its exceptions.
                stopTask.ContinueWith(t => Logger.LogException(t.Exception),
                    TaskContinuationOptions.OnlyOnFaulted);
                if (!stopTask.IsCompleted)
                {
                    Logger.Log(
                        "Waiting for the recorder modules to stop before quitting the application. The application will stop automatically when finished.");
                }
            }

            if (_wantsToQuit)
                return false;

            QuitWhenStopped();
            _wantsToQuit = true;
            return false;
        }

        private async void QuitWhenStopped()
        {
            // Task.Yield resumes on the next frame through UnitySynchronizationContext.
            while (_context.Status is not RecorderStatus.Stopped)
                await Task.Yield();
            Application.Quit();
        }

        private void OnApplicationQuitting()
        {
            if (_context.Status is RecorderStatus.Recording or RecorderStatus.Stopping)
                ForceStopRecordingInternal();
        }

        private void Awake()
        {
            _context.CallModules(nameof(IRecorderModule.Awake), (module, ctx) => module.Awake(ctx));

            var recorderSettings = _context.SettingsProvider.GetOrCreate<RecorderSettings>();

            if (!recorderSettings.StartOnPlay)
                return;

            // Called by Unity at scene load: report the failure instead of throwing into the engine.
            try
            {
                StartRecordingInternal(recorderSettings.DefaultRecordPrefix, recorderSettings.DefaultRecordExtraMetadata);
            }
            catch (Exception e)
            {
                ErrorReporter.Report($"{nameof(PlumeRecorder)}.{nameof(RecorderSettings.StartOnPlay)}",
                    "Failed to start recording on play. Nothing is recorded.", e);
            }
        }

        /// <summary>
        /// Ensures that the recorder is recording. If it is not, an <see cref="InvalidOperationException"/> is thrown.
        /// Only called by internal methods.
        /// </summary>
        /// <exception cref="InvalidOperationException">Thrown if the recorder is not recording.</exception>
        // Read once: another thread can stop the recording between a check and the use of the record.
        private Record GetRecordOrThrow()
        {
            var record = _context.CurrentRecord;
            if (_context.Status is not RecorderStatus.Recording || record == null)
                throw new InvalidOperationException("Recorder is not recording.");
            return record;
        }

        public void Dispose()
        {
            _context.CallModules(nameof(IRecorderModule.Destroy), (module, ctx) => module.Destroy(ctx),
                includeUninitialized: true);
        }
    }
}