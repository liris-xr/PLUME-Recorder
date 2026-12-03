using System;
using System.Collections.Concurrent;
using System.Threading;
using Google.Protobuf;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Sample.ProtoBurst;
using ProtoBurst;
using ProtoBurst.Packages.ProtoBurst.Runtime;
using Unity.Collections;

namespace PLUME.Core.Recorder
{
    public class Record : IDisposable
    {
        public readonly RecordMetadata Metadata;

        /// <summary>
        /// Relative time since the recording started. This is the time that should be used for timestamping samples.
        /// </summary>
        public ulong Time => InternalClock.ElapsedNanoseconds;

        /// <summary>
        /// Relative time since the recording started. This is the time that should be used for timestamping samples inside fixed updates.
        /// </summary>
        public ulong FixedTime { get; internal set; }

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

        internal Record(Clock clock, RecordMetadata metadata, Allocator allocator)
        {
            InternalClock = clock;
            Metadata = metadata;
            _timelessDataBuffer = new DataChunks(allocator);
            _declarationsBuffer = new DataChunks(allocator);
            _dataChunksTimestampedDataBuffer = new DataChunksTimestamped(allocator);
            Identifiers = new RecordIdentifiers(RecordDeclaration);
        }

        // ReSharper restore Unity.ExpensiveCode

        public void RecordTimelessManagedSample(IMessage msg) => RecordTimelessManagedSample(msg, _timelessDataBuffer);

        /// <summary>
        /// Records a declaration: timeless, but written once, unlike the other timeless samples repeated at each
        /// keyframe segment. Readers read the declarations of the whole record before replaying from a keyframe.
        /// </summary>
        internal void RecordDeclaration(IMessage msg) => RecordTimelessManagedSample(msg, _declarationsBuffer);

        private void RecordTimelessManagedSample(IMessage msg, DataChunks target)
        {
            var typeUrl = SampleTypeUrl.Alloc(msg.Descriptor, Allocator.Persistent);
            var sampleSize = msg.CalculateSize();
            var sampleBytes = new NativeList<byte>(sampleSize, Allocator.Persistent);
            var bytes = msg.ToByteArray();

            unsafe
            {
                fixed (byte* bytesPtr = bytes)
                {
                    sampleBytes.AddRange(bytesPtr, sampleSize);
                }
            }

            RecordTimelessSample(sampleBytes, typeUrl, target);
            typeUrl.Dispose();
            sampleBytes.Dispose();
        }

        // ReSharper restore Unity.ExpensiveCode

        public void RecordTimestampedManagedSample(IMessage msg)
        {
            RecordTimestampedManagedSample(msg, Time);
        }

        // ReSharper restore Unity.ExpensiveCode

        public void RecordTimestampedManagedSample(IMessage msg, ulong timestamp)
        {
            var typeUrl = SampleTypeUrl.Alloc(msg.Descriptor, Allocator.Persistent);
            var bytes = msg.ToByteArray();
            var sampleBytes = new NativeList<byte>(bytes.Length, Allocator.Persistent);

            unsafe
            {
                fixed (byte* bytesPtr = bytes)
                {
                    sampleBytes.AddRange(bytesPtr, bytes.Length);
                }
            }

            RecordTimestampedSample(sampleBytes, typeUrl, timestamp);
            typeUrl.Dispose();
            sampleBytes.Dispose();
        }
        
        public void RecordTimestampedSample(byte[] bytes, SampleTypeUrl typeUrl, ulong timestamp)
        {
            var sampleBytes = new NativeList<byte>(bytes.Length, Allocator.Persistent);

            unsafe
            {
                fixed (byte* bytesPtr = bytes)
                {
                    sampleBytes.AddRange(bytesPtr, bytes.Length);
                }
            }

            RecordTimestampedSample(sampleBytes, typeUrl, timestamp);
            sampleBytes.Dispose();
        }
        
        public void RecordTimestampedSample(Span<byte> bytes, SampleTypeUrl typeUrl, ulong timestamp)
        {
            var sampleBytes = new NativeList<byte>(bytes.Length, Allocator.Persistent);

            unsafe
            {
                fixed (byte* bytesPtr = bytes)
                {
                    sampleBytes.AddRange(bytesPtr, bytes.Length);
                }
            }

            RecordTimestampedSample(sampleBytes, typeUrl, timestamp);
            sampleBytes.Dispose();
        }

        public void RecordTimelessSample<T>(T msg) where T : unmanaged, IProtoBurstMessage
        {
            var typeUrl = msg.GetTypeUrl(Allocator.Persistent);
            var sampleBytes = msg.ToBytes(Allocator.Persistent);
            RecordTimelessSample(sampleBytes, typeUrl);
            typeUrl.Dispose();
            sampleBytes.Dispose();
        }

        public void RecordTimestampedSample<T>(T msg) where T : unmanaged, IProtoBurstMessage
        {
            RecordTimestampedSample(msg, Time);
        }

        public void RecordTimestampedSample<T>(T msg, ulong timestamp) where T : unmanaged, IProtoBurstMessage
        {
            var typeUrl = msg.GetTypeUrl(Allocator.Persistent);
            var sampleBytes = msg.ToBytes(Allocator.Persistent);
            RecordTimestampedSample(sampleBytes, typeUrl, timestamp);
            typeUrl.Dispose();
            sampleBytes.Dispose();
        }

        public void RecordTimelessSample(NativeList<byte> sampleBytes, SampleTypeUrl typeUrl) =>
            RecordTimelessSample(sampleBytes, typeUrl, _timelessDataBuffer);

        private void RecordTimelessSample(NativeList<byte> sampleBytes, SampleTypeUrl typeUrl, DataChunks target)
        {
            var typeUrlBytes = typeUrl.AsList();
            var packedSample = PackedSample.Pack(ref sampleBytes, ref typeUrlBytes, Allocator.Persistent);

            var size = packedSample.ComputeSize();
            var packedSize = size + BufferWriterExtensions.ComputeLengthPrefixSize(size);

            var bytes = new NativeList<byte>(packedSize, Allocator.Persistent);
            var buffer = new BufferWriter(bytes);

            buffer.WriteLength(size);
            packedSample.WriteTo(ref buffer);

            lock (_timelessDataBufferLock)
            {
                if (!_disposed)
                    target.Add(bytes.AsArray().AsReadOnlySpan());
            }

            packedSample.Dispose();
            bytes.Dispose();
        }

        public void RecordTimestampedSample(NativeList<byte> sampleBytes, SampleTypeUrl typeUrl)
        {
            RecordTimestampedSample(sampleBytes, typeUrl, Time);
        }

        public void RecordTimestampedSample(NativeList<byte> sampleBytes, SampleTypeUrl typeUrl, ulong timestamp)
        {
            var typeUrlBytes = typeUrl.AsList();
            var packedSample = PackedSample.Pack(timestamp, ref sampleBytes, ref typeUrlBytes, Allocator.Persistent);

            var size = packedSample.ComputeSize();
            var packedSize = size + BufferWriterExtensions.ComputeLengthPrefixSize(size);

            var bytes = new NativeList<byte>(packedSize, Allocator.Persistent);
            var buffer = new BufferWriter(bytes);

            buffer.WriteLength(size);
            packedSample.WriteTo(ref buffer);

            lock (_timestampedDataBufferLock)
            {
                if (!_disposed)
                    _dataChunksTimestampedDataBuffer.Add(bytes.AsArray().AsReadOnlySpan(), timestamp);
            }

            packedSample.Dispose();
            bytes.Dispose();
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