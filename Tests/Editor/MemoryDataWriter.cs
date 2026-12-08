using System;
using System.Collections.Generic;
using System.IO;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Writer;
using PLUME.Sample;

namespace Tests.Editor
{
    /// <summary>
    /// A record output kept in memory: the samples a record file holds, and when it was flushed and closed.
    /// </summary>
    internal sealed class MemoryDataWriter : IDataWriter
    {
        // Written by the dispatcher thread, read by the test.
        private readonly MemoryStream _bytes = new();

        /// <summary>The length of the bytes written when last flushed.</summary>
        public long FlushedLength { get; private set; }

        public int CloseCount { get; private set; }

        public void WriteDeclarations(DataChunks dataChunks) => Write(dataChunks.GetDataSpan());

        public void WriteTimelessData(DataChunks dataChunks) => Write(dataChunks.GetDataSpan());

        public void WriteTimestampedData(DataChunksTimestamped dataChunks) =>
            Write(dataChunks.GetDataSpan(0, dataChunks.ChunksCount));

        private void Write(ReadOnlySpan<byte> bytes)
        {
            lock (_bytes)
                _bytes.Write(bytes);
        }

        public void Flush()
        {
            lock (_bytes)
                FlushedLength = _bytes.Length;
        }

        public void Close() => CloseCount++;

        /// <summary>The samples in the first <paramref name="length"/> bytes written, all of them by default.</summary>
        public List<PackedSample> Samples(long length = long.MaxValue)
        {
            lock (_bytes)
            {
                using var stream = new MemoryStream(_bytes.GetBuffer(), 0, (int)Math.Min(length, _bytes.Length));
                var samples = new List<PackedSample>();
                while (stream.Position < stream.Length)
                    samples.Add(PackedSample.Parser.ParseDelimitedFrom(stream));
                return samples;
            }
        }
    }
}
