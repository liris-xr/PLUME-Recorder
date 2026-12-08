using System.Collections.Generic;
using System.IO;
using Google.Protobuf;
using PLUME.Sample;

namespace PLUME.Core.Recorder.Writer
{
    /// <summary>Reads a record as <see cref="FileDataWriter"/> writes it.</summary>
    public static class RecordReader
    {
        /// <summary>The metadata and the metrics (duration, keyframes) of a record, from its .meta file.</summary>
        public static (Sample.RecordMetadata Metadata, RecordMetrics Metrics) ReadMeta(string metaPath)
        {
            using var meta = File.OpenRead(metaPath);
            return (Sample.RecordMetadata.Parser.ParseDelimitedFrom(meta),
                RecordMetrics.Parser.ParseDelimitedFrom(meta));
        }

        /// <summary>
        /// The samples of a record from <paramref name="offset"/> on, in the order written: 0 for the whole record, or
        /// the offset of a keyframe of its metrics to read from that keyframe, after the timeless samples written again
        /// before it. The file stays open until the enumeration ends.
        /// </summary>
        public static IEnumerable<PackedSample> ReadSamples(string recordPath, long offset = 0)
        {
            foreach (var segment in ReadSegments(recordPath, offset))
            foreach (var sample in ReadSamples(segment))
                yield return sample;
        }

        /// <summary>The samples of uncompressed record data, each length prefixed.</summary>
        internal static IEnumerable<PackedSample> ReadSamples(Stream data)
        {
            using var input = new CodedInputStream(data, true);
            while (!input.IsAtEnd)
            {
                var sample = new PackedSample();
                input.ReadMessage(sample);
                yield return sample;
            }
        }

        /// <summary>
        /// The keyframe segments of a record from <paramref name="offset"/> on, each decompressed, to be read whole
        /// before the next one.
        /// </summary>
        internal static IEnumerable<Stream> ReadSegments(string recordPath, long offset)
        {
            using var file = File.OpenRead(recordPath);
            file.Position = offset;
            // A decoder may stop at the end of its LZ4 frame: the next segment then gets a decoder of its own.
            while (file.Position < file.Length)
            {
                using var segment = SegmentCodec.Decode(file);
                yield return segment;
            }
        }
    }
}
