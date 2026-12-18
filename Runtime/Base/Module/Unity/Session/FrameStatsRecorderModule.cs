using System.Diagnostics;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Core.Utils;
using PLUME.Sample.Unity;
using UnityEngine;
using UnityEngine.Scripting;

namespace PLUME.Base.Module.Unity.Session
{
    /// <summary>
    /// Records the timings of the application frames every second, aggregated: their durations, the CPU and GPU times
    /// that <see cref="FrameTimingManager"/> measures, and the main thread time that the recorder takes. Measured every
    /// application frame, including the frames skipped by the recording rate.
    /// </summary>
    [Preserve]
    public class FrameStatsRecorderModule : FrameDataRecorderModule<NoFrameData>
    {
        private struct FrameStatsEarlyUpdate
        {
        }

        private const ulong Interval = 1_000_000_000; // in nanoseconds
        private static readonly double MicrosecondsPerTick = 1e6 / Stopwatch.Frequency;

        private readonly FrameTiming[] _timings = new FrameTiming[1];
        // Reused: a sample is serialized when recorded.
        private readonly FrameStats _sample = new();
        private FrameRecorderModule _frameRecorder;
        private long _lastRecorderTicks;
        private ulong _nextRecordTime;
        private TimeAggregate _frameTime;
        private TimeAggregate _cpuTime;
        private TimeAggregate _gpuTime;
        private TimeAggregate _recorderTime;

        /// <summary>The mean and the maximum of durations, in microseconds.</summary>
        internal struct TimeAggregate
        {
            private double _sum;
            private uint _count;

            public uint Max { get; private set; }
            public uint Mean => _count == 0 ? 0 : (uint)(_sum / _count + 0.5);
            public bool IsEmpty => _count == 0;

            public void Add(double microseconds)
            {
                var rounded = (uint)(microseconds + 0.5);
                _sum += microseconds;
                _count++;
                if (rounded > Max)
                    Max = rounded;
            }
        }

        protected override void OnCreate(RecorderContext ctx)
        {
            base.OnCreate(ctx);
            ctx.TryGetRecorderModule(out _frameRecorder);
            PlayerLoopUtils.InjectEarlyUpdate<FrameStatsEarlyUpdate>(() => AddFrame(ctx));
        }

        protected override void OnStartRecording(RecorderContext ctx)
        {
            base.OnStartRecording(ctx);
            _nextRecordTime = Interval;
            _lastRecorderTicks = _frameRecorder?.MainThreadTicks ?? 0;
            ResetAggregates();
        }

        protected override NoFrameData CollectFrameData(FrameInfo frameInfo, RecorderContext ctx) => null;

        private void AddFrame(RecorderContext ctx)
        {
            if (!ctx.IsRecordingWith(this))
                return;

            _frameTime.Add(Time.unscaledDeltaTime * 1e6);

            // Without it, the timings stay those of the frame before the last capture.
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, _timings) == 1)
            {
                // Zero when the platform does not measure it.
                if (_timings[0].cpuFrameTime > 0)
                    _cpuTime.Add(_timings[0].cpuFrameTime * 1000);
                if (_timings[0].gpuFrameTime > 0)
                    _gpuTime.Add(_timings[0].gpuFrameTime * 1000);
            }

            if (_frameRecorder != null)
            {
                var ticks = _frameRecorder.MainThreadTicks;
                _recorderTime.Add((ticks - _lastRecorderTicks) * MicrosecondsPerTick);
                _lastRecorderTicks = ticks;
            }

            var time = ctx.CurrentRecord.Time;
            if (time < _nextRecordTime)
                return;

            _nextRecordTime = time + Interval;
            Fill(_sample, _frameTime, _cpuTime, _gpuTime, _recorderTime);
            ctx.CurrentRecord.RecordTimestampedManagedSample(_sample);
            ResetAggregates();
        }

        private void ResetAggregates()
        {
            _frameTime = default;
            _cpuTime = default;
            _gpuTime = default;
            _recorderTime = default;
        }

        /// <summary>Sets the sample to the aggregates: the CPU and GPU times only when measured.</summary>
        internal static void Fill(FrameStats sample, TimeAggregate frameTime, TimeAggregate cpuTime,
            TimeAggregate gpuTime, TimeAggregate recorderTime)
        {
            sample.FrameTimeMean = frameTime.Mean;
            sample.FrameTimeMax = frameTime.Max;
            sample.ClearCpuTimeMean();
            sample.ClearCpuTimeMax();
            sample.ClearGpuTimeMean();
            sample.ClearGpuTimeMax();
            if (!cpuTime.IsEmpty)
            {
                sample.CpuTimeMean = cpuTime.Mean;
                sample.CpuTimeMax = cpuTime.Max;
            }

            if (!gpuTime.IsEmpty)
            {
                sample.GpuTimeMean = gpuTime.Mean;
                sample.GpuTimeMax = gpuTime.Max;
            }

            sample.RecorderTimeMean = recorderTime.Mean;
            sample.RecorderTimeMax = recorderTime.Max;
        }
    }
}
