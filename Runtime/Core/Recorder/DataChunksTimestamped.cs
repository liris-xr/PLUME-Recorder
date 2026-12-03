using System;
using System.Runtime.CompilerServices;
using Unity.Burst;
using Unity.Collections;

namespace PLUME.Core.Recorder
{
    [BurstCompile]
    [GenerateTestsForBurstCompatibility]
    public struct DataChunksTimestamped : IDisposable
    {
        internal DataChunks DataChunks;
        internal NativeList<ulong> Timestamps;

        public int ChunksCount => DataChunks.ChunksCount;

        public DataChunksTimestamped(Allocator allocator)
        {
            DataChunks = new DataChunks(allocator);
            Timestamps = new NativeList<ulong>(allocator);
        }

        public void Add(ReadOnlySpan<byte> chunkData, ulong timestamp)
        {
            CheckIsCreated();
            if (chunkData.Length == 0)
                return;

            if (Timestamps.IsEmpty || timestamp > Timestamps[^1])
            {
                DataChunks.Add(chunkData);
                Timestamps.Add(timestamp);
                return;
            }

            var chunkIndex = Timestamps.BinarySearch(timestamp);

            if (chunkIndex >= 0)
            {
                DataChunks.MergeIntoChunk(chunkIndex, chunkData);
                return;
            }

            // In this case, chunk index is the bitwise complement of the index of the next element that is larger
            // than timestamp or, if there is no larger element, the bitwise complement of Count.
            var nearestChunkIndex = ~chunkIndex;
            DataChunks.Insert(nearestChunkIndex, chunkData);
            Timestamps.InsertRange(nearestChunkIndex, 1);
            Timestamps[nearestChunkIndex] = timestamp;
        }

        public bool TryRemoveAll(DataChunksTimestamped dst)
        {
            CheckIsCreated();
            dst.Clear();

            if (DataChunks.IsEmpty())
                return false;

            dst.DataChunks.Add(DataChunks);
            dst.Timestamps.AddRange(Timestamps.AsArray());
            DataChunks.Clear();
            Timestamps.Clear();
            return true;
        }

        public bool TryRemoveAllBeforeTimestamp(ulong timestamp, DataChunksTimestamped dst, bool inclusive)
        {
            CheckIsCreated();
            dst.Clear();

            if (DataChunks.IsEmpty())
                return false;

            var chunkIndex = Timestamps.BinarySearch(timestamp);

            // Exact match, a chunk has the same timestamp
            if (chunkIndex >= 0)
            {
                if (!inclusive)
                    chunkIndex -= 1;
            }
            else
            {
                chunkIndex = ~chunkIndex - 1;
            }

            // Nothing to pop
            if (chunkIndex < 0)
                return false;

            var nRemovedChunks = chunkIndex + 1;
            var dataChunks = DataChunks.GetDataSpan(0, nRemovedChunks);
            var chunksLength = DataChunks.GetLengthsSpan(0, nRemovedChunks);
            var timestamps = Timestamps.AsArray().AsReadOnlySpan()[..nRemovedChunks];
            dst.DataChunks.AddRange(dataChunks, chunksLength);
            dst.Timestamps.InsertRange(0, nRemovedChunks);
            timestamps.CopyTo(dst.Timestamps.AsArray());

            DataChunks.RemoveRange(0, nRemovedChunks);
            Timestamps.RemoveRange(0, nRemovedChunks);
            return true;
        }

        public bool IsEmpty()
        {
            CheckIsCreated();
            return DataChunks.IsEmpty();
        }

        public void Clear()
        {
            CheckIsCreated();
            DataChunks.Clear();
            Timestamps.Clear();
        }

        public void Dispose()
        {
            CheckIsCreated();
            DataChunks.Dispose();
            Timestamps.Dispose();
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private void CheckIsCreated()
        {
            if (!IsCreated)
                throw new InvalidOperationException($"{nameof(DataChunksTimestamped)} is not created.");
        }

        public bool IsCreated => DataChunks.IsCreated && Timestamps.IsCreated;

        public Span<byte> GetDataSpan(int chunkIndex, int count)
        {
            return DataChunks.GetDataSpan(chunkIndex, count);
        }
    }
}