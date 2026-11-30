using System.Diagnostics;

namespace PLUME.Core.Recorder
{
    public class Clock
    {
        private readonly Stopwatch _clock = new();

        public void Start()
        {
            _clock.Start();
        }

        public void Restart()
        {
            _clock.Restart();
        }

        public void Stop()
        {
            _clock.Stop();
        }

        public void Reset()
        {
            _clock.Reset();
        }

        public bool IsRunning()
        {
            return _clock.IsRunning;
        }

        // In floating point: a tick frequency that does not divide 1e9 would truncate the factor and slow the clock.
        private static readonly double NanosecondsPerTick = 1e9 / Stopwatch.Frequency;

        public ulong ElapsedNanoseconds => (ulong)(_clock.ElapsedTicks * NanosecondsPerTick);
    }
}