using System;

namespace PLUME.Base.Module.LSL
{
    /// <summary>The LSL streams of the network, through liblsl.</summary>
    internal class LibLslStreamSource : ILslStreamSource
    {
        public double LocalClock() => Lsl.local_clock();

        public ILslResolver CreateResolver(string predicate, double forgetAfter) =>
            new LibLslResolver(new ContinuousResolver(predicate, forgetAfter));
    }

    internal class LibLslResolver : ILslResolver
    {
        private readonly ContinuousResolver _resolver;

        public LibLslResolver(ContinuousResolver resolver) => _resolver = resolver;

        public ILslStreamInfo[] Results() =>
            Array.ConvertAll(_resolver.results(), info => (ILslStreamInfo)new LibLslStreamInfo(info));

        public void Dispose() => _resolver.Dispose();
    }

    internal class LibLslStreamInfo : ILslStreamInfo
    {
        private readonly StreamInfo _info;

        public LibLslStreamInfo(StreamInfo info) => _info = info;

        public string Name => _info.name();
        public string Uid => _info.uid();
        public string SourceId => _info.source_id();
        public channel_format_t ChannelFormat => _info.channel_format();
        public int ChannelCount => _info.channel_count();
        public double NominalSampleRate => _info.nominal_srate();
        public string Xml => _info.as_xml();

        public ILslInlet OpenInlet()
        {
            var inlet = new StreamInlet(_info);

            // liblsl only sends the samples pushed once the stream is open, which the first pull does otherwise. A
            // zero timeout starts opening it in the background.
            try
            {
                inlet.open_stream(0);
            }
            catch (TimeoutException)
            {
            }

            return new LibLslInlet(inlet);
        }
    }

    internal class LibLslInlet : ILslInlet
    {
        private readonly StreamInlet _inlet;

        public LibLslInlet(StreamInlet inlet) => _inlet = inlet;

        public void WaitForFullInfo(double timeout)
        {
            using (_inlet.info(timeout))
            {
            }
        }

        public double TimeCorrection(double timeout) => _inlet.time_correction(timeout);

        public int PullChunk<T>(T[] dataBuffer, double[] timestampBuffer, int channelCount) =>
            _inlet.pull_chunk(dataBuffer, timestampBuffer, channelCount);

        public void Close() => _inlet.close_stream();
    }
}
