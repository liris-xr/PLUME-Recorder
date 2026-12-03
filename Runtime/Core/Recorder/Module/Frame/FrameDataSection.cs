using System;
using System.Collections.Generic;
using Google.Protobuf;
using ProtoBurst;
using ProtoBurst.Message;
using ProtoBurst.Packages.ProtoBurst.Runtime;
using Unity.Collections;

namespace PLUME.Core.Recorder.Module.Frame
{
    /// <summary>
    /// One phase of a frame's samples (see <see cref="FrameDataWriter"/>). Samples are written straight into it, each as
    /// an entry of the frame's data: an Any holding the sample.
    /// </summary>
    public struct FrameDataSection
    {
        private NativeList<byte> _frameDataRawBytes;

        internal FrameDataSection(NativeList<byte> frameDataRawBytes)
        {
            _frameDataRawBytes = frameDataRawBytes;
        }

        internal int Length => _frameDataRawBytes.Length;

        /// <summary>Size of a sample's entry in a frame's data.</summary>
        public static int SerializedSampleSize(int typeUrlLength, int sampleSize)
        {
            var anySize = Any.ComputeSize(typeUrlLength, sampleSize);
            return BufferWriterExtensions.ComputeTagSize(Sample.ProtoBurst.Unity.Frame.DataFieldTag) +
                   BufferWriterExtensions.ComputeLengthPrefixSize(anySize) + anySize;
        }

        /// <summary>A writer appending to the section, with room for <paramref name="size"/> more bytes.</summary>
        public BufferWriter Reserve(int size)
        {
            var capacity = _frameDataRawBytes.Length + size;
            if (_frameDataRawBytes.Capacity < capacity)
                _frameDataRawBytes.SetCapacity(Math.Max(capacity, 2 * _frameDataRawBytes.Capacity));
            return new BufferWriter(_frameDataRawBytes);
        }

        public void WriteManaged<T>(T sample) where T : IMessage
        {
            var sampleTypeUrl = SampleTypeUrl.Alloc(sample.Descriptor, Allocator.Persistent);
            WriteManaged(sample, sampleTypeUrl.AsArray());
            sampleTypeUrl.Dispose();
        }

        public void WriteManagedBatch<T>(IList<T> samples) where T : IMessage
        {
            if (samples.Count == 0)
                return;

            var sampleTypeUrl = SampleTypeUrl.Alloc(samples[0].Descriptor, Allocator.Persistent);
            var sampleTypeUrlBytes = sampleTypeUrl.AsArray();

            // ReSharper disable once ForCanBeConvertedToForeach
            for (var sampleIdx = 0; sampleIdx < samples.Count; sampleIdx++)
                WriteManaged(samples[sampleIdx], sampleTypeUrlBytes);

            sampleTypeUrl.Dispose();
        }

        // Serialized in place, rather than to a byte array then copied.
        private void WriteManaged<T>(T sample, NativeArray<byte> sampleTypeUrlBytes) where T : IMessage
        {
            var sampleSize = sample.CalculateSize();
            var bufferWriter = Reserve(SerializedSampleSize(sampleTypeUrlBytes.Length, sampleSize));

            bufferWriter.WriteTag(Sample.ProtoBurst.Unity.Frame.DataFieldTag);
            bufferWriter.WriteLength(Any.ComputeSize(sampleTypeUrlBytes.Length, sampleSize));
            bufferWriter.WriteTag(Any.TypeUrlTag);
            bufferWriter.WriteLengthPrefixedBytes(ref sampleTypeUrlBytes);
            bufferWriter.WriteTag(Any.ValueTag);
            bufferWriter.WriteLength(sampleSize);

            var sampleStart = _frameDataRawBytes.Length;
            _frameDataRawBytes.ResizeUninitialized(sampleStart + sampleSize);
            sample.WriteTo(_frameDataRawBytes.AsArray().AsSpan().Slice(sampleStart, sampleSize));
        }

        public void Write<TU>(TU sample) where TU : unmanaged, IProtoBurstMessage
        {
            var sampleTypeUrl = sample.GetTypeUrl(Allocator.Persistent);
            var sampleTypeUrlBytes = sampleTypeUrl.AsArray();

            var sampleSize = sample.ComputeSize();
            var bufferWriter = Reserve(SerializedSampleSize(sampleTypeUrlBytes.Length, sampleSize));

            bufferWriter.WriteTag(Sample.ProtoBurst.Unity.Frame.DataFieldTag);
            bufferWriter.WriteLength(Any.ComputeSize(sampleTypeUrlBytes.Length, sampleSize));
            Any.WriteTo(ref sampleTypeUrlBytes, ref sample, ref bufferWriter);

            sampleTypeUrl.Dispose();
        }

        public void WriteBatch<TU, TV>(NativeArray<TU> samples, TV batchSerializer, int batchSize = 128)
            where TU : unmanaged, IProtoBurstMessage
            where TV : struct, IFrameDataBatchSerializer<TU>
        {
            if (samples.Length == 0)
                return;

            batchSerializer.SerializeFrameDataBatch(samples, _frameDataRawBytes, batchSize);
        }

        public void WriteRaw(NativeList<byte> frameDataRawBytes)
        {
            _frameDataRawBytes.AddRange(frameDataRawBytes.AsArray());
        }

        internal void WriteTo(ref BufferWriter bufferWriter) => bufferWriter.WriteBytes(ref _frameDataRawBytes);

        internal void CopyTo(NativeList<byte> frameData) => frameData.AddRange(_frameDataRawBytes.AsArray());

        internal void Clear() => _frameDataRawBytes.Clear();

        internal void Dispose() => _frameDataRawBytes.Dispose();
    }
}
