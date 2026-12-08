using ProtoBurst;
using ProtoBurst.Packages.ProtoBurst.Runtime;
using Unity.Burst;
using Unity.Collections;

namespace PLUME.Sample.ProtoBurst.Unity
{
    /// <summary>
    /// A ComponentIdentifier message, for samples serialized in jobs: the component's id in the record, assigned and
    /// declared on the main thread by RecorderContext.GetComponentIdentifierPayload. 0 is none.
    /// </summary>
    [BurstCompile]
    public readonly struct ComponentId : IProtoBurstMessage
    {
        public static readonly FixedString128Bytes TypeUrl = "fr.liris.plume/plume.sample.unity.ComponentIdentifier";

        private static readonly uint IdFieldTag =
            WireFormat.MakeTag(Sample.Unity.ComponentIdentifier.IdFieldNumber, WireFormat.WireType.VarInt);

        public readonly uint Id;

        public ComponentId(uint id)
        {
            Id = id;
        }

        // Proto3 omits a default value: none is an empty message.
        public int ComputeSize()
        {
            return Id == 0
                ? 0
                : BufferWriterExtensions.ComputeTagSize(IdFieldTag) + BufferWriterExtensions.ComputeUInt32Size(Id);
        }

        public void WriteTo(ref BufferWriter bufferWriter)
        {
            if (Id == 0)
                return;

            bufferWriter.WriteTag(IdFieldTag);
            bufferWriter.WriteUInt32(Id);
        }

        public SampleTypeUrl GetTypeUrl(Allocator allocator)
        {
            return SampleTypeUrl.Alloc(TypeUrl, allocator);
        }
    }
}
