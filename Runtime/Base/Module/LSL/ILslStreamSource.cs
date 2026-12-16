using System;

namespace PLUME.Base.Module.LSL
{
    /// <summary>
    /// The LSL streams the module records: liblsl's, or in-memory ones testing the module without a network.
    /// </summary>
    internal interface ILslStreamSource
    {
        /// <summary>The LSL clock, in seconds, which the corrected timestamps of the streams are on.</summary>
        double LocalClock();

        /// <summary>Resolves the streams matching the predicate in the background, until disposed.</summary>
        /// <param name="forgetAfter">Seconds after which a stream no longer seen is no longer resolved.</param>
        ILslResolver CreateResolver(string predicate, double forgetAfter);
    }

    internal interface ILslResolver : IDisposable
    {
        /// <summary>The streams currently resolved.</summary>
        ILslStreamInfo[] Results();
    }

    internal interface ILslStreamInfo
    {
        string Name { get; }
        string Uid { get; }

        /// <summary>Identifies the source of the stream, kept when the source restarts. Empty if unknown.</summary>
        string SourceId { get; }

        channel_format_t ChannelFormat { get; }
        int ChannelCount { get; }

        /// <summary>Samples per second, 0 for irregular streams.</summary>
        double NominalSampleRate { get; }

        string Xml { get; }

        /// <summary>Opens an inlet receiving the samples pushed from now on.</summary>
        ILslInlet OpenInlet();
    }

    internal interface ILslInlet
    {
        /// <summary>Waits for the stream's full info, fetched in the background.</summary>
        /// <exception cref="TimeoutException">Not received within the timeout, in seconds.</exception>
        void WaitForFullInfo(double timeout);

        /// <summary>The offset to add to the stream's timestamps to map them to the local clock.</summary>
        /// <exception cref="TimeoutException">No first measure within the timeout, in seconds.</exception>
        double TimeCorrection(double timeout);

        /// <summary>
        /// Pulls the samples received, up to the size of the buffers. Waits for the stream's full info, without timeout,
        /// then for no sample.
        /// </summary>
        /// <returns>The number of samples pulled.</returns>
        /// <exception cref="LostException">The stream is lost.</exception>
        int PullChunk<T>(T[] dataBuffer, double[] timestampBuffer, int channelCount);

        void Close();
    }
}
