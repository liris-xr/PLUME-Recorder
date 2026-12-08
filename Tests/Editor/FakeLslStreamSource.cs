using System;
using System.Linq;
using System.Threading;
using PLUME.Base.Module.LSL;

namespace Tests.Editor
{
    /// <summary>LSL streams in memory, resolved at each resolution, on a clock stopped at 0.</summary>
    internal class FakeLslStreamSource : ILslStreamSource, ILslResolver
    {
        private readonly FakeLslStream[] _streams;
        private int _resolutions;

        public FakeLslStreamSource(params FakeLslStream[] streams) => _streams = streams;

        public int Resolutions => Volatile.Read(ref _resolutions);

        public double LocalClock() => 0;

        public ILslResolver CreateResolver(string predicate, double forgetAfter) => this;

        public ILslStreamInfo[] Results()
        {
            Interlocked.Increment(ref _resolutions);
            return _streams.ToArray<ILslStreamInfo>();
        }

        public void Dispose()
        {
        }
    }

    /// <summary>A stream whose samples are all received when its inlet is opened, pulled in order.</summary>
    internal class FakeLslStream : ILslStreamInfo, ILslInlet
    {
        private readonly Array _channelValues;
        private readonly double[] _timestamps;
        private double _clockOffset;
        private int _openedInlets;
        private int _pulledSamples;

        public FakeLslStream(string uid, channel_format_t format, Array channelValues, double[] timestamps)
        {
            Uid = uid;
            ChannelFormat = format;
            ChannelCount = channelValues.Length / timestamps.Length;
            _channelValues = channelValues;
            _timestamps = timestamps;
        }

        public string Name => Uid;
        public string Uid { get; }
        public string SourceId => "";
        public channel_format_t ChannelFormat { get; }
        public int ChannelCount { get; }
        public double NominalSampleRate => 0;
        public string Xml => $"<info><name>{Uid}</name></info>";

        public volatile bool FullInfoReceived = true;

        // liblsl would block the recorder thread forever.
        public volatile bool PulledBeforeFullInfo;

        /// <summary>The offset to the local clock, NaN until measured.</summary>
        public double ClockOffset
        {
            get => Volatile.Read(ref _clockOffset);
            set => Volatile.Write(ref _clockOffset, value);
        }

        public int OpenedInlets => Volatile.Read(ref _openedInlets);
        public int PulledSamples => Volatile.Read(ref _pulledSamples);
        public bool IsPulled => PulledSamples == _timestamps.Length;

        public ILslInlet OpenInlet()
        {
            Interlocked.Increment(ref _openedInlets);
            return this;
        }

        public void WaitForFullInfo(double timeout)
        {
            if (!FullInfoReceived)
                throw new TimeoutException();
        }

        public double TimeCorrection(double timeout) =>
            double.IsNaN(ClockOffset) ? throw new TimeoutException() : ClockOffset;

        public int PullChunk<T>(T[] dataBuffer, double[] timestampBuffer, int channelCount)
        {
            if (!FullInfoReceived)
                PulledBeforeFullInfo = true;

            var pulled = PulledSamples;
            var count = Math.Min(timestampBuffer.Length, _timestamps.Length - pulled);
            Array.Copy(_channelValues, pulled * channelCount, dataBuffer, 0, count * channelCount);
            Array.Copy(_timestamps, pulled, timestampBuffer, 0, count);
            Volatile.Write(ref _pulledSamples, pulled + count);
            return count;
        }

        public void Close()
        {
        }
    }
}
