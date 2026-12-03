using System;
using PLUME.Sample.LSL;

namespace PLUME.Base.Module.LSL
{
    public abstract class BufferedInlet
    {
        public readonly string StreamId;
        public readonly string Name;
        public readonly int ChannelCount;
        public readonly double NominalSampleRate;
        public readonly channel_format_t ChannelFormat;
        public readonly string Uid;
        public readonly string SourceId;
        public readonly string InfoXml;
        protected readonly StreamInlet Inlet;

        // Reused for each of its samples, by the recorder thread only.
        internal readonly StreamSample Sample;

        // liblsl blocks until its first estimate, which a remote host can take seconds to give: waited for once,
        // then the last estimate is reused while a new one is not available.
        private const double FirstTimeCorrectionTimeout = 2;
        private const double TimeCorrectionTimeout = 0.1;
        private double _timeCorrection;
        private bool _waitedForTimeCorrection;

        protected BufferedInlet(StreamInfo info, uint streamId)
        {
            StreamId = streamId.ToString();
            Inlet = new StreamInlet(info);
            Name = info.name();
            ChannelCount = info.channel_count();
            NominalSampleRate = info.nominal_srate();
            ChannelFormat = info.channel_format();
            Uid = info.uid();
            SourceId = info.source_id();
            InfoXml = info.as_xml();
            Sample = new StreamSample { StreamId = StreamId };
        }

        public abstract int PullChunk();

        public abstract Array GetDataBuffer();

        public abstract double[] GetTimestampBuffer();

        /// <summary>The offset from the stream's clock to the local one, or the last known one if not available.</summary>
        /// <param name="changed">Whether it differs from the one returned before, or is the first one.</param>
        public double TimeCorrection(out bool changed)
        {
            var previous = _timeCorrection;
            changed = !_waitedForTimeCorrection;
            var timeout = _waitedForTimeCorrection ? TimeCorrectionTimeout : FirstTimeCorrectionTimeout;
            _waitedForTimeCorrection = true;

            try
            {
                _timeCorrection = Inlet.time_correction(timeout);
            }
            catch (TimeoutException)
            {
            }

            changed |= _timeCorrection != previous;
            return _timeCorrection;
        }

        public void Close()
        {
            Inlet.close_stream();
        }
    }

    public class BufferedInlet<T> : BufferedInlet
    {
        // Flattened buffer for all channels values interleaved by sample.
        private readonly T[] _dataBuffer;
        // Timestamps buffer for each pulled sample.
        private readonly double[] _timestampBuffer;

        private const int MinBufferSamples = 64;

        /**
         * @param info Stream information such as source_id, uid, hostname, ...
         * @param maxChunkDuration Duration, in seconds, of buffer passed to pull_chunk. This must be > than average frame interval.
         */
        public BufferedInlet(StreamInfo info, uint streamId, double maxChunkDuration = 0.2) : base(info, streamId)
        {
            // Irregular streams (e.g. markers) have a nominal rate of 0.
            var bufSamples = Math.Max(MinBufferSamples, (int)Math.Ceiling(info.nominal_srate() * maxChunkDuration));
            var nChannels = info.channel_count();
            _dataBuffer = new T[bufSamples * nChannels];
            _timestampBuffer = new double[bufSamples];
        }

        /// <summary>
        /// Pull a chunk of data from the inlet into the buffer.
        /// </summary>
        /// <returns>
        /// The number of samples actually pulled. This can be less than the buffer size (in number of samples) if there was not enough data in the inlet to satisfy the chunk request.
        /// </returns>
        public override int PullChunk()
        {
            try
            {
                return Inlet.pull_chunk(_dataBuffer, _timestampBuffer, ChannelCount);
            }
            catch (LostException)
            {
                return 0;
            }
        }

        public override Array GetDataBuffer()
        {
            return _dataBuffer;
        }

        public override double[] GetTimestampBuffer()
        {
            return _timestampBuffer;
        }
    }
}