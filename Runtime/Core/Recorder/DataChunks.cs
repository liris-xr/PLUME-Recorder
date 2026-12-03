using System;
using System.Runtime.CompilerServices;
using Unity.Burst;
using Unity.Collections;

namespace PLUME.Core.Recorder
{
    [BurstCompile]
    [GenerateTestsForBurstCompatibility]
    public struct DataChunks : IDisposable
    {
        private NativeList<byte> _data;
        private NativeList<int> _chunksLengths;

        public int ChunksCount => _chunksLengths.Length;
        public int DataLength => _data.Length;

        public DataChunks(Allocator allocator)
        {
            _data = new NativeList<byte>(allocator);
            _chunksLengths = new NativeList<int>(allocator);
        }

        public void Add(DataChunks chunks)
        {
            CheckIsCreated();
            InsertRange(ChunksCount, chunks._data.AsArray(), chunks._chunksLengths.AsArray());
        }

        public void Add(ReadOnlySpan<byte> chunk)
        {
            CheckIsCreated();
            Insert(ChunksCount, chunk);
        }

        public void AddRange(ReadOnlySpan<byte> chunksData, ReadOnlySpan<int> chunksLength)
        {
            CheckIsCreated();
            InsertRange(ChunksCount, chunksData, chunksLength);
        }

        public void Insert(int chunkIndex, ReadOnlySpan<byte> chunkData)
        {
            CheckIsCreated();
            if (chunkData.Length == 0)
                return;

            var byteIndex = GetFirstByteIndex(chunkIndex);

            _data.InsertRange(byteIndex, chunkData.Length);
            _chunksLengths.InsertRange(chunkIndex, 1);

            var dstSpan = _data.AsArray().AsSpan().Slice(byteIndex, chunkData.Length);
            chunkData.CopyTo(dstSpan);

            _chunksLengths[chunkIndex] = chunkData.Length;
        }

        public void InsertRange(int chunkIndex, ReadOnlySpan<byte> chunkData, ReadOnlySpan<int> chunksLength)
        {
            CheckIsCreated();

            if (chunkData.Length == 0)
                return;
            if (chunksLength.Length == 0)
                return;

            var byteIndex = GetFirstByteIndex(chunkIndex);
            var chunksCount = chunksLength.Length;

            _data.InsertRange(byteIndex, chunkData.Length);
            _chunksLengths.InsertRange(chunkIndex, chunksCount);
            chunkData.CopyTo(_data.AsArray().AsSpan().Slice(byteIndex, chunkData.Length));
            chunksLength.CopyTo(_chunksLengths.AsArray().AsSpan().Slice(chunkIndex, chunksCount));
        }

        /// <summary>
        /// Merge the data with the chunk at the given index. The data is merged at the end of the chunk.
        /// </summary>
        public void MergeIntoChunk(int chunkIndex, ReadOnlySpan<byte> chunkData)
        {
            CheckIsCreated();
            if (chunkData.Length == 0)
                return;

            var byteIndex = GetFirstByteIndex(chunkIndex) + GetLength(chunkIndex);

            _data.InsertRange(byteIndex, chunkData.Length);
            chunkData.CopyTo(_data.AsArray().AsSpan().Slice(byteIndex, chunkData.Length));
            _chunksLengths[chunkIndex] += chunkData.Length;
        }

        public bool TryRemoveAll(DataChunks dst)
        {
            CheckIsCreated();
            dst.Clear();

            if (ChunksCount == 0)
                return false;

            dst.AddRange(GetDataSpan(), GetLengthsSpan());
            RemoveAll();
            return true;
        }

        public void RemoveRange(int chunkIndex, int count)
        {
            CheckIsCreated();
            var lastChunkIndex = chunkIndex + count - 1;
            var firstByteIndex = GetFirstByteIndex(chunkIndex);
            var lastByteIndex = GetFirstByteIndex(lastChunkIndex) + GetLength(lastChunkIndex);
            var byteLength = lastByteIndex - firstByteIndex;

            _data.RemoveRange(firstByteIndex, byteLength);
            _chunksLengths.RemoveRange(chunkIndex, count);
        }

        public void RemoveAll()
        {
            CheckIsCreated();
            _data.Clear();
            _chunksLengths.Clear();
        }

        public int GetFirstByteIndex(int chunkIdx)
        {
            CheckIsCreated();

            if (chunkIdx == 0)
                return 0;

            if (chunkIdx == ChunksCount)
                return DataLength;

            // Perform a cumulative sum of the chunk lengths.
            // We either start summing from the start or the end of the data to minimize the number of iterations.
            if (chunkIdx > ChunksCount / 2)
            {
                var byteIndex = DataLength;

                for (var i = ChunksCount - 1; i >= chunkIdx; i--)
                {
                    byteIndex -= _chunksLengths[i];
                }

                return byteIndex;
            }
            else
            {
                var byteIndex = 0;

                for (var i = 0; i < chunkIdx; i++)
                {
                    byteIndex += _chunksLengths[i];
                }

                return byteIndex;
            }
        }

        public bool IsEmpty()
        {
            CheckIsCreated();
            return _data.Length == 0;
        }

        public void Clear()
        {
            CheckIsCreated();
            _data.Clear();
            _chunksLengths.Clear();
        }

        public Span<byte> GetDataSpan(int chunkIndex, int count)
        {
            CheckIsCreated();
            var lastChunkIndex = chunkIndex + count - 1;
            var firstByteIndex = GetFirstByteIndex(chunkIndex);
            var lastByteIndex = GetFirstByteIndex(lastChunkIndex) + GetLength(lastChunkIndex);
            var byteLength = lastByteIndex - firstByteIndex;
            return _data.AsArray().GetSubArray(firstByteIndex, byteLength).AsSpan();
        }

        public Span<byte> GetDataSpan()
        {
            CheckIsCreated();
            return _data.AsArray().AsSpan();
        }

        public int GetLength(int chunkIdx)
        {
            CheckIsCreated();
            return _chunksLengths[chunkIdx];
        }

        public Span<int> GetLengthsSpan(int chunkIndex, int count)
        {
            CheckIsCreated();
            return _chunksLengths.AsArray().GetSubArray(chunkIndex, count).AsSpan();
        }

        public Span<int> GetLengthsSpan()
        {
            CheckIsCreated();
            return _chunksLengths.AsArray().AsSpan();
        }

        public void Dispose()
        {
            if (!IsCreated)
                throw new InvalidOperationException($"{nameof(DataChunks)} is not created.");

            _data.Dispose();
            _chunksLengths.Dispose();
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void CheckIsCreated()
        {
            if (!IsCreated)
                throw new InvalidOperationException($"{nameof(DataChunks)} is not created.");
        }

        public bool IsCreated => _data.IsCreated && _chunksLengths.IsCreated;
    }
}