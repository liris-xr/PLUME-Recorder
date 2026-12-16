using System;
using System.Collections.Concurrent;
using System.Threading;
using Google.Protobuf;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Core.Recorder.Writer;
using PLUME.Sample.ProtoBurst;
using ProtoBurst;
using ProtoBurst.Message;
using ProtoBurst.Packages.ProtoBurst.Runtime;
using Unity.Collections;

namespace PLUME.Core.Recorder
{
    /// <summary>
    /// A recording in progress: its samples until written, and the files they are written to. Samples are of three
    /// kinds, by what a reader starting from a keyframe needs:
    /// <list type="bullet">
    /// <item>timestamped samples, written once in timestamp order: a keyframe's segment holds those from the keyframe
    /// on;</item>
    /// <item>timeless samples, written again at the start of every keyframe segment: what reading any segment needs,
    /// such as the record metadata, settings or stream definitions. Each segment repeats them all: a one-off event
    /// is timestamped instead;</item>
    /// <item>declarations, timeless but written once: readers read those of the whole record before replaying from a
    /// keyframe.</item>
    /// </list>
    /// </summary>
    public class Record : IDisposable
    {
        public readonly RecordMetadata Metadata;

        /// <summary>Where the record is written, named once for all its files.</summary>
        public readonly RecordFiles Files;

        /// <summary>
        /// Relative time since the recording started. This is the time that should be used for timestamping samples.
        /// </summary>
        public ulong Time => InternalClock.ElapsedNanoseconds;

        internal readonly Clock InternalClock;

        private DataChunks _timelessDataBuffer;
        private DataChunks _declarationsBuffer;
        private DataChunksTimestamped _dataChunksTimestampedDataBuffer;
        private readonly object _timelessDataBufferLock = new();
        private readonly object _timestampedDataBufferLock = new();

        /// <summary>The ids samples refer to the record's objects by.</summary>
        internal readonly RecordIdentifiers Identifiers;

        // Samples recorded after disposal, e.g. by another thread when the recording stops, are dropped.
        private bool _disposed;

        // Keyframes announced before their frame sample is recorded, in order, for the writer to start their segment.
        private readonly ConcurrentQueue<FrameInfo> _keyframes = new();

        internal void AddKeyframe(FrameInfo frame) => _keyframes.Enqueue(frame);

        internal bool TryPeekKeyframe(out FrameInfo frame) => _keyframes.TryPeek(out frame);

        internal void RemoveKeyframe() => _keyframes.TryDequeue(out _);

        // Sizes in the file of the current keyframe segment and of its keyframe, with the timeless samples written again
        // before it: measured by the file writer, long.MaxValue for a keyframe not written yet.
        private long _segmentSize;
        private long _keyframeSize;

        internal void SetSegmentSize(long size) => Interlocked.Exchange(ref _segmentSize, size);

        internal void SetKeyframeSize(long size) => Interlocked.Exchange(ref _keyframeSize, size);

        /// <summary>
        /// Whether a keyframe can start: none waits for its segment, and the current keyframe takes at most the share
        /// of its segment. Not limited without a file writer, which measures them.
        /// </summary>
        internal bool CanStartKeyframe(float maxShare) => _keyframes.IsEmpty &&
                                                          Interlocked.Read(ref _keyframeSize) <=
                                                          maxShare * (double)Interlocked.Read(ref _segmentSize);

        /// <param name="directory">Where the record's files are written, the persistent data path by default.</param>
        internal Record(Clock clock, RecordMetadata metadata, Allocator allocator, string directory = null)
        {
            InternalClock = clock;
            Metadata = metadata;
            Files = RecordFiles.Create(metadata, directory ?? UnityEngine.Application.persistentDataPath);
            _timelessDataBuffer = new DataChunks(allocator);
            _declarationsBuffer = new DataChunks(allocator);
            _dataChunksTimestampedDataBuffer = new DataChunksTimestamped(allocator);
            Identifiers = new RecordIdentifiers(RecordDeclaration);
        }

        public void RecordTimelessManagedSample(IMessage msg) => RecordManagedSample(msg, null, _timelessDataBuffer);

        /// <summary>Records a declaration (see <see cref="Record"/>).</summary>
        internal void RecordDeclaration(IMessage msg) => RecordManagedSample(msg, null, _declarationsBuffer);

        public void RecordTimestampedManagedSample(IMessage msg) => RecordTimestampedManagedSample(msg, Time);

        public void RecordTimestampedManagedSample(IMessage msg, ulong timestamp) =>
            RecordManagedSample(msg, timestamp, default);

        public void RecordTimestampedSample(ReadOnlySpan<byte> bytes, SampleTypeUrl typeUrl, ulong timestamp) =>
            RecordSample(bytes, typeUrl, timestamp, default);

        public void RecordTimelessSample<T>(T msg) where T : unmanaged, IProtoBurstMessage =>
            RecordSample(msg, null, _timelessDataBuffer);

        public void RecordTimestampedSample<T>(T msg) where T : unmanaged, IProtoBurstMessage =>
            RecordTimestampedSample(msg, Time);

        public void RecordTimestampedSample<T>(T msg, ulong timestamp) where T : unmanaged, IProtoBurstMessage =>
            RecordSample(msg, timestamp, default);

        public void RecordTimelessSample(NativeList<byte> sampleBytes, SampleTypeUrl typeUrl) =>
            RecordSample(sampleBytes.AsArray().AsReadOnlySpan(), typeUrl, null, _timelessDataBuffer);

        public void RecordTimestampedSample(NativeList<byte> sampleBytes, SampleTypeUrl typeUrl) =>
            RecordTimestampedSample(sampleBytes, typeUrl, Time);

        public void RecordTimestampedSample(NativeList<byte> sampleBytes, SampleTypeUrl typeUrl, ulong timestamp) =>
            RecordSample(sampleBytes.AsArray().AsReadOnlySpan(), typeUrl, timestamp, default);

        // Each sample is written once, whole, into a buffer of its size: its value straight after its header. Timeless
        // samples are added to the given target.
        private void RecordManagedSample(IMessage msg, ulong? timestamp, DataChunks timelessTarget)
        {
            var typeUrl = SampleTypeUrl.Alloc(msg.Descriptor, Allocator.Persistent);
            var valueSize = msg.CalculateSize();
            var bytes = BeginSample(timestamp, typeUrl, valueSize, out _);
            var valueStart = bytes.Length;
            bytes.ResizeUninitialized(valueStart + valueSize);
            msg.WriteTo(bytes.AsArray().AsSpan().Slice(valueStart, valueSize));
            EndSample(bytes, timestamp, timelessTarget);
            typeUrl.Dispose();
        }

        private void RecordSample<T>(T msg, ulong? timestamp, DataChunks timelessTarget)
            where T : unmanaged, IProtoBurstMessage
        {
            var typeUrl = msg.GetTypeUrl(Allocator.Persistent);
            var bytes = BeginSample(timestamp, typeUrl, msg.ComputeSize(), out var writer);
            msg.WriteTo(ref writer);
            EndSample(bytes, timestamp, timelessTarget);
            typeUrl.Dispose();
        }

        private unsafe void RecordSample(ReadOnlySpan<byte> value, SampleTypeUrl typeUrl, ulong? timestamp,
            DataChunks timelessTarget)
        {
            var bytes = BeginSample(timestamp, typeUrl, value.Length, out var writer);
            fixed (byte* valuePtr = value)
                writer.WriteBytes(valuePtr, value.Length);
            EndSample(bytes, timestamp, timelessTarget);
        }

        private static NativeList<byte> BeginSample(ulong? timestamp, SampleTypeUrl typeUrl, int valueSize,
            out BufferWriter writer)
        {
            var typeUrlBytes = typeUrl.AsArray();
            var bytes = new NativeList<byte>(SampleSize(timestamp, typeUrlBytes.Length, valueSize), Allocator.Persistent);
            writer = new BufferWriter(bytes);
            WriteSampleHeader(ref writer, timestamp, ref typeUrlBytes, valueSize);
            return bytes;
        }

        private void EndSample(NativeList<byte> bytes, ulong? timestamp, DataChunks timelessTarget)
        {
            if (timestamp is { } time)
                RecordTimestampedSampleBytes(bytes.AsArray().AsReadOnlySpan(), time);
            else
            {
                lock (_timelessDataBufferLock)
                {
                    if (!_disposed)
                        timelessTarget.Add(bytes.AsArray().AsReadOnlySpan());
                }
            }

            bytes.Dispose();
        }

        /// <summary>Records a timestamped sample written as the record stores it (see <see cref="SampleSize"/>).</summary>
        internal void RecordTimestampedSampleBytes(ReadOnlySpan<byte> bytes, ulong timestamp)
        {
            lock (_timestampedDataBufferLock)
            {
                if (!_disposed)
                    _dataChunksTimestampedDataBuffer.Add(bytes, timestamp);
            }
        }

        /// <summary>
        /// Size of a sample as the record stores it: length prefixed, packed with its timestamp if it has one, its value
        /// in an Any.
        /// </summary>
        internal static int SampleSize(ulong? timestamp, int typeUrlLength, int valueSize)
        {
            var packedSize = PackedSampleSize(timestamp, typeUrlLength, valueSize);
            return BufferWriterExtensions.ComputeLengthPrefixSize(packedSize) + packedSize;
        }

        private static int PackedSampleSize(ulong? timestamp, int typeUrlLength, int valueSize)
        {
            var anySize = Any.ComputeSize(typeUrlLength, valueSize);
            var size = BufferWriterExtensions.ComputeTagSize(PackedSample.PayloadFieldTag) +
                       BufferWriterExtensions.ComputeLengthPrefixSize(anySize) + anySize;

            if (timestamp is { } time)
                size += BufferWriterExtensions.ComputeTagSize(PackedSample.TimestampFieldTag) +
                        BufferWriterExtensions.ComputeUInt64Size(time);
            return size;
        }

        /// <summary>Writes a sample as the record stores it (see <see cref="SampleSize"/>) up to its value.</summary>
        internal static void WriteSampleHeader(ref BufferWriter writer, ulong? timestamp,
            ref NativeArray<byte> typeUrlBytes, int valueSize)
        {
            writer.WriteLength(PackedSampleSize(timestamp, typeUrlBytes.Length, valueSize));

            if (timestamp is { } time)
            {
                writer.WriteTag(PackedSample.TimestampFieldTag);
                writer.WriteUInt64(time);
            }

            writer.WriteTag(PackedSample.PayloadFieldTag);
            writer.WriteLength(Any.ComputeSize(typeUrlBytes.Length, valueSize));
            writer.WriteTag(Any.TypeUrlTag);
            writer.WriteLengthPrefixedBytes(ref typeUrlBytes);
            writer.WriteTag(Any.ValueTag);
            writer.WriteLength(valueSize);
        }

        /// <summary>
        /// Moves the samples to write into the given buffers: the timestamped samples up to
        /// <paramref name="maxTimestamp"/> (all of them if null), then the declarations and the other timeless samples.
        /// In this order, a timeless sample recorded before a timestamped one is moved with it or earlier, so writing the
        /// declarations, then the timeless samples first writes, for instance, a declaration before the samples that
        /// use it, whatever their timestamps.
        /// </summary>
        internal void RemoveSamplesToWrite(DataChunks declarations, DataChunks timeless,
            DataChunksTimestamped timestamped, ulong? maxTimestamp)
        {
            lock (_timestampedDataBufferLock)
            {
                if (maxTimestamp is { } max)
                    _dataChunksTimestampedDataBuffer.TryRemoveAllBeforeTimestamp(max, timestamped, true);
                else
                    _dataChunksTimestampedDataBuffer.TryRemoveAll(timestamped);
            }

            lock (_timelessDataBufferLock)
            {
                _declarationsBuffer.TryRemoveAll(declarations);
                _timelessDataBuffer.TryRemoveAll(timeless);
            }
        }

        public void Dispose()
        {
            lock (_timestampedDataBufferLock)
            lock (_timelessDataBufferLock)
            {
                if (_disposed)
                    return;

                _disposed = true;
                _timelessDataBuffer.Dispose();
                _declarationsBuffer.Dispose();
                _dataChunksTimestampedDataBuffer.Dispose();
            }
        }
    }
}