using System;
using System.Threading;
using System.Threading.Tasks;
using Unity.Collections;
using UnityEngine.Profiling;

namespace PLUME.Core.Recorder.Writer
{
    /// <summary>Writes a record to its output on its own thread, from its creation until stopped.</summary>
    public class DataDispatcher
    {
        // Timestamped samples are written this long after their timestamp, so that samples recorded slightly late
        // (e.g. by other threads) are still written in timestamp order.
        private const ulong WriteDelayNanoseconds = 1_000_000;

        private readonly Record _record;
        private readonly IDataWriter _output;
        private readonly Thread _thread;

        // Read by the dispatcher thread.
        private volatile bool _running = true;

        // Held around each removal and write of a batch, so that batches are written in the order they are removed, and
        // around flush and close: the output is not thread-safe and flush runs on the main thread.
        private readonly object _lock = new();
        private bool _closed;
        // Set by the dispatcher thread once it wrote everything recorded: the record is closed cleanly only then.
        private volatile bool _endWritten;

        internal DataDispatcher(Record record, IDataWriter output)
        {
            _record = record;
            _output = output;
            _thread = new Thread(DispatchLoop)
            {
                Name = "DataDispatcher.DispatchThread",
                IsBackground = false
            };
            _thread.Start();
        }

        private void DispatchLoop()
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
                        DispatchData(tmpDeclarations, tmpTimelessDataChunks, tmpDataChunksTimestamped,
                            Math.Max(_record.Time, WriteDelayNanoseconds) - WriteDelayNanoseconds);
                    }
                    catch (Exception e)
                    {
                        ErrorReporter.Report($"{nameof(DataDispatcher)}.{nameof(DispatchLoop)}",
                            "Failed to write recorded data. That data is lost, recording continues.", e);
                    }

                    if (_running)
                        Thread.Sleep(1);
                }

                DispatchData(tmpDeclarations, tmpTimelessDataChunks, tmpDataChunksTimestamped, null);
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

        private void DispatchData(DataChunks declarations, DataChunks timeless, DataChunksTimestamped timestamped,
            ulong? maxTimestamp)
        {
            lock (_lock)
            {
                _record.RemoveSamplesToWrite(declarations, timeless, timestamped, maxTimestamp);

                if (_closed)
                    return;

                if (!declarations.IsEmpty())
                    _output.WriteDeclarations(declarations);
                if (!timeless.IsEmpty())
                    _output.WriteTimelessData(timeless);
                if (!timestamped.IsEmpty())
                    _output.WriteTimestampedData(timestamped);
            }
        }

        internal async Task StopAsync()
        {
            _running = false;
            await Task.Run(_thread.Join);
            Close();
        }

        internal void Stop()
        {
            _running = false;
            _thread.Join();
            Close();
        }

        // Once: an abort can stop the dispatcher while a stop waits for its thread.
        private void Close()
        {
            lock (_lock)
            {
                if (_closed)
                    return;

                _closed = true;
                var closedCleanly = _endWritten;
                try
                {
                    _output.Close();
                }
                catch (Exception e)
                {
                    closedCleanly = false;
                    ErrorReporter.Report($"{_output.GetType().Name}.{nameof(IDataWriter.Close)}",
                        "Failed to close the record output. The record file may be truncated.", e);
                }

                // The recording this output belongs to is still the current one: a new one starts after it closes.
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
                DispatchData(declarations, timeless, timestamped, null);

            lock (_lock)
            {
                if (_closed)
                    return;

                // Called from Unity's pause callback, which must never throw.
                try
                {
                    _output.Flush();
                }
                catch (Exception e)
                {
                    ErrorReporter.Report($"{_output.GetType().Name}.{nameof(IDataWriter.Flush)}",
                        "Failed to flush the record output on application pause. Data may be lost if the application is killed.", e);
                }
            }
        }
    }
}
