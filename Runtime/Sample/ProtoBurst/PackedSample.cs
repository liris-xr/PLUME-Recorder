using ProtoBurst;

namespace PLUME.Sample.ProtoBurst
{
    /// <summary>The fields of a packed sample, written by <see cref="PLUME.Core.Recorder.Record"/>.</summary>
    public static class PackedSample
    {
        public static readonly uint TimestampFieldTag =
            WireFormat.MakeTag(Sample.PackedSample.TimestampFieldNumber, WireFormat.WireType.VarInt);

        public static readonly uint PayloadFieldTag =
            WireFormat.MakeTag(Sample.PackedSample.PayloadFieldNumber, WireFormat.WireType.LengthDelimited);
    }
}
