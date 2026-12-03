using ProtoBurst;
using ProtoBurst.Packages.ProtoBurst.Runtime;
using Unity.Collections;

namespace PLUME.Sample.ProtoBurst.Unity
{
    /// <summary>
    /// Writes a frame sample around its data (see <see cref="PLUME.Core.Recorder.Module.Frame.FrameDataWriter"/>),
    /// which is already serialized as the entries of its repeated data field.
    /// </summary>
    public static class Frame
    {
        public static readonly FixedString128Bytes TypeUrl = "fr.liris.plume/plume.sample.unity.Frame";

        public static readonly uint FrameNumberFieldTag =
            WireFormat.MakeTag(Sample.Unity.Frame.FrameNumberFieldNumber, WireFormat.WireType.VarInt);

        public static readonly uint DataFieldTag =
            WireFormat.MakeTag(Sample.Unity.Frame.DataFieldNumber, WireFormat.WireType.LengthDelimited);

        public static readonly uint KeyframeFieldTag =
            WireFormat.MakeTag(Sample.Unity.Frame.KeyframeFieldNumber, WireFormat.WireType.VarInt);

        public static readonly uint SnapshotFieldTag =
            WireFormat.MakeTag(Sample.Unity.Frame.SnapshotFieldNumber, WireFormat.WireType.VarInt);

        public static int ComputeSize(int frameNumber, int dataLength, bool keyframe, bool snapshot)
        {
            var size = BufferWriterExtensions.ComputeTagSize(FrameNumberFieldTag) +
                       BufferWriterExtensions.ComputeInt32Size(frameNumber) +
                       dataLength;

            if (keyframe)
                size += BufferWriterExtensions.ComputeTagSize(KeyframeFieldTag) + 1;
            if (snapshot)
                size += BufferWriterExtensions.ComputeTagSize(SnapshotFieldTag) + 1;

            return size;
        }

        /// <summary>Writes the fields before the data.</summary>
        public static void WriteHeader(ref BufferWriter bufferWriter, int frameNumber)
        {
            bufferWriter.WriteTag(FrameNumberFieldTag);
            bufferWriter.WriteInt32(frameNumber);
        }

        /// <summary>Writes the fields after the data.</summary>
        public static void WriteTrailer(ref BufferWriter bufferWriter, bool keyframe, bool snapshot)
        {
            // A bool is encoded as the varint 1, and omitted when false.
            if (keyframe)
            {
                bufferWriter.WriteTag(KeyframeFieldTag);
                bufferWriter.WriteInt32(1);
            }

            if (snapshot)
            {
                bufferWriter.WriteTag(SnapshotFieldTag);
                bufferWriter.WriteInt32(1);
            }
        }
    }
}
