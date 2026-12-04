using System.Collections.Generic;
using System.IO;
using PLUME.Core.Recorder;
using PLUME.Sample;
using Unity.Collections;

namespace Tests.Editor
{
    internal static class RecordTestUtils
    {
        /// <summary>Takes the timestamped samples recorded so far, in timestamp order.</summary>
        public static List<PackedSample> TakeTimestampedSamples(this Record record)
        {
            using var declarations = new DataChunks(Allocator.Temp);
            using var timeless = new DataChunks(Allocator.Temp);
            using var timestamped = new DataChunksTimestamped(Allocator.Temp);
            record.RemoveSamplesToWrite(declarations, timeless, timestamped, null);
            if (timestamped.IsEmpty())
                return new List<PackedSample>();

            using var stream = new MemoryStream(timestamped.GetDataSpan(0, timestamped.ChunksCount).ToArray());
            var samples = new List<PackedSample>();
            while (stream.Position < stream.Length)
                samples.Add(PackedSample.Parser.ParseDelimitedFrom(stream));
            return samples;
        }
    }
}
