using System;
using System.Threading;
using System.Threading.Tasks;
using Unity.Collections;
using UnityEngine.Profiling;

namespace PLUME.Core.Recorder.Writer
{
    public class DataDispatcher
    {
        // Timestamped samples are written this long after their timestamp, so that samples recorded slightly late
        // (e.g. by other threads) are still written in timestamp order.
        private const ulong WriteDelayNanoseconds = 1_000_000;

        // Read by the dispatcher thread.
        private volatile bool _running;
        private Thread _dispatcherThread;

        private IDataWriter[] _outputs;
        // Held around each removal and write of a batch, so that batches are written in the order they are removed, and
        // around flush and close: outputs are not thread-safe and flush runs on the main thread.
        private readonly object _lock = new();
        private Record _record;
        // Set by the dispatcher thread once it wrote everything recorded: the record is closed cleanly only then.
        private volatile bool _endWritten;

        internal void Start(Record record)
        {
            _record = record;
            _endWritten = false;
            var fileDataWriter = new FileDataWriter(record);

            var thread = new Thread(() => DispatchLoop(record))
            {
                Name = "DataDispatcher.DispatchThread",
                IsBackground = false
            };

            lock (_lock)
            {
                _outputs = new IDataWriter[] { fileDataWriter };
                _dispatcherThread = thread;
            }

            _running = true;
            thread.Start();
        }

        private void DispatchLoop(Record record)
        {
            Profiler.BeginThreadProfiling("PLUME", "DataDispatcher");

            DataChunks tmpDeclarations = new(Allocator.Persistent);
            DataChunks tmpTimelessDataChunks = new(Allocator.Persistent);
            DataChunksTimestamped tmpDataChunksTimestamped = new(Allocator.Persistent);

            try
            {
                while (_running)
                {
                    // Data that fails to be written is lost, but the thread must survive to write the rest.
                    try
                    {
                        DispatchData(record, tmpDeclarations, tmpTimelessDataChunks, tmpDataChunksTimestamped,
                            Math.Max(record.Time, WriteDelayNanoseconds) - WriteDelayNanoseconds);
                    }
                    catch (Exception e)
                    {
                        ErrorReporter.Report($"{nameof(DataDispatcher)}.{nameof(DispatchLoop)}",
                            "Failed to write recorded data. That data is lost, recording continues.", e);
                    }

                    if (_running)
                        Thread.Sleep(1);
                }

                DispatchData(record, tmpDeclarations, tmpTimelessDataChunks, tmpDataChunksTimestamped, null);
                _endWritten = true;
            }
            catch (Exception e)
            {
                ErrorReporter.Report($"{nameof(DataDispatcher)}.{nameof(DispatchData)}",
                    "Failed to write the end of the record. The record file may be truncated.", e);
            }
            finally
            {
                tmpDeclarations.Dispose();
                tmpTimelessDataChunks.Dispose();
                tmpDataChunksTimestamped.Dispose();
                Profiler.EndThreadProfiling();
            }
        }

        private void DispatchData(Record record, DataChunks declarations, DataChunks timeless,
            DataChunksTimestamped timestamped, ulong? maxTimestamp)
        {
            lock (_lock)
            {
                record.RemoveSamplesToWrite(declarations, timeless, timestamped, maxTimestamp);

                if (_outputs == null)
                    return;

                foreach (var output in _outputs)
                {
                    if (!declarations.IsEmpty())
                        output.WriteDeclarations(declarations);
                    if (!timeless.IsEmpty())
                        output.WriteTimelessData(timeless);
                    if (!timestamped.IsEmpty())
                        output.WriteTimestampedData(timestamped);
                }
            }
        }

        internal async Task StopAsync()
        {
            _running = false;
            var thread = _dispatcherThread;
            var outputs = _outputs;

            if (thread != null)
                await Task.Run(thread.Join);

            CloseOutputs(thread, outputs);
        }

        internal void Stop()
        {
            _running = false;
            var thread = _dispatcherThread;
            var outputs = _outputs;
            thread?.Join();
            CloseOutputs(thread, outputs);
        }

        // Closes the given outputs only: while an asynchronous stop waits for its thread, a force stop can close them
        // and a new recording start.
        private void CloseOutputs(Thread thread, IDataWriter[] outputs)
        {
            lock (_lock)
            {
                if (_dispatcherThread == thread)
                    _dispatcherThread = null;

                if (outputs == null || _outputs != outputs)
                    return;

                _outputs = null;
                var closedCleanly = _endWritten;
                foreach (var output in outputs)
                {
                    // Each output must get the chance to close its file, even if another one fails.
                    try
                    {
                        output.Close();
                    }
                    catch (Exception e)
                    {
                        closedCleanly = false;
                        ErrorReporter.Report($"{output.GetType().Name}.{nameof(IDataWriter.Close)}",
                            "Failed to close a record output. The record file may be truncated.", e);
                    }
                }

                // The recording these outputs belong to is still the current one: a new one starts after they close.
                if (closedCleanly)
                    ErrorReporter.Health.MarkClosedCleanly();
            }
        }

        public void OnApplicationPaused()
        {
            if (!_running)
                return;

            Logger.Log("Application paused detected. Flushing data.");

            // Synchronous on purpose: the application may be suspended as soon as this callback returns. Everything
            // recorded is written first: the application may be killed while paused.
            using (var declarations = new DataChunks(Allocator.Temp))
            using (var timeless = new DataChunks(Allocator.Temp))
            using (var timestamped = new DataChunksTimestamped(Allocator.Temp))
                DispatchData(_record, declarations, timeless, timestamped, null);

            lock (_lock)
            {
                if (_outputs == null)
                    return;

                foreach (var output in _outputs)
                {
                    // Called from Unity's pause callback, which must never throw.
                    try
                    {
                        output.Flush();
                    }
                    catch (Exception e)
                    {
                        ErrorReporter.Report($"{output.GetType().Name}.{nameof(IDataWriter.Flush)}",
                            "Failed to flush a record output on application pause. Data may be lost if the application is killed.", e);
                    }
                }
            }
        }
    }
}