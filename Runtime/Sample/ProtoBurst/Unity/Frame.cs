using System;
using ProtoBurst;
using ProtoBurst.Packages.ProtoBurst.Runtime;
using Unity.Burst;
using Unity.Collections;

namespace PLUME.Sample.ProtoBurst.Unity
{
    [BurstCompile]
    public struct Frame : IProtoBurstMessage, IDisposable
    {
        public static readonly FixedString128Bytes TypeUrl = "fr.liris.plume/plume.sample.unity.Frame";

        public static readonly uint FrameNumberFieldTag =
            WireFormat.MakeTag(Sample.Unity.Frame.FrameNumberFieldNumber, WireFormat.WireType.VarInt);

        public static readonly uint DataFieldTag =
            WireFormat.MakeTag(Sample.Unity.Frame.DataFieldNumber, WireFormat.WireType.LengthDelimited);

        public static readonly uint KeyframeFieldTag =
            WireFormat.MakeTag(Sample.Unity.Frame.KeyframeFieldNumber, WireFormat.WireType.VarInt);

        private readonly int _frameNumber;
        private readonly bool _keyframe;
        private NativeList<byte> _frameDataRawBytes;

        private Frame(int frameNumber, bool keyframe, NativeList<byte> frameDataRawBytes)
        {
            _frameNumber = frameNumber;
            _keyframe = keyframe;
            _frameDataRawBytes = frameDataRawBytes;
        }

        public static Frame Pack(int frameNumber, bool keyframe, ref NativeList<byte> frameDataRawBytes,
            Allocator allocator)
        {
            var frameDataRawBytesCopy = new NativeList<byte>(frameDataRawBytes.Length, allocator);
            frameDataRawBytesCopy.AddRange(frameDataRawBytes.AsArray());
            return new Frame(frameNumber, keyframe, frameDataRawBytesCopy);
        }

        public void WriteTo(ref BufferWriter bufferWriter)
        {
            bufferWriter.WriteTag(FrameNumberFieldTag);
            bufferWriter.WriteInt32(_frameNumber);
            bufferWriter.WriteBytes(ref _frameDataRawBytes);

            // A bool is encoded as the varint 1, and omitted when false.
            if (!_keyframe)
                return;
            bufferWriter.WriteTag(KeyframeFieldTag);
            bufferWriter.WriteInt32(1);
        }

        public int ComputeSize()
        {
            var size = BufferWriterExtensions.ComputeTagSize(FrameNumberFieldTag) +
                       BufferWriterExtensions.ComputeInt32Size(_frameNumber) +
                       _frameDataRawBytes.Length;

            if (_keyframe)
                size += BufferWriterExtensions.ComputeTagSize(KeyframeFieldTag) + 1;

            return size;
        }

        public static void WriteTo(int frameNumber, ref NativeArray<byte> frameDataRawBytes,
            ref BufferWriter bufferWriter)
        {
            bufferWriter.WriteTag(FrameNumberFieldTag);
            bufferWriter.WriteInt32(frameNumber);
            bufferWriter.WriteBytes(ref frameDataRawBytes);
        }

        public SampleTypeUrl GetTypeUrl(Allocator allocator)
        {
            return SampleTypeUrl.Alloc(TypeUrl, allocator);
        }

        public void Dispose()
        {
            _frameDataRawBytes.Dispose();
        }
    }
}