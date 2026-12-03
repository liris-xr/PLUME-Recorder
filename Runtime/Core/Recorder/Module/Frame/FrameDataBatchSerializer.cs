using ProtoBurst;
using Unity.Collections;
using Unity.Jobs;

namespace PLUME.Core.Recorder.Module.Frame
{
    public struct FrameDataBatchSerializer<TU> : IFrameDataBatchSerializer<TU> where TU : unmanaged, IProtoBurstMessage
    {
        private FrameDataBatchPrepareSerializeJob<TU> _prepareBatchJob;
        private FrameDataBatchSerializeJob<TU> _serializeBatchJob;

        public FrameDataBatchSerializer(
            FrameDataBatchPrepareSerializeJob<TU> prepareBatchJob,
            FrameDataBatchSerializeJob<TU> serializeBatchJob)
        {
            _prepareBatchJob = prepareBatchJob;
            _serializeBatchJob = serializeBatchJob;
        }
        
        public void SerializeFrameDataBatch(NativeArray<TU> samples, NativeList<byte> output, int batchSize = 128)
        {
            if (samples.Length == 0)
                return;

            var sampleTypeUrl = samples[0].GetTypeUrl(Allocator.Persistent);

            var totalSize = new NativeArray<int>(1, Allocator.Persistent);
            var serializedSampleSizes = new NativeArray<int>(samples.Length, Allocator.Persistent);
            var sampleSizes = new NativeArray<int>(samples.Length, Allocator.Persistent);

            totalSize[0] = 0;

            _prepareBatchJob.TotalSize = totalSize;
            _prepareBatchJob.Samples = samples;
            _prepareBatchJob.SampleTypeUrlBytes = sampleTypeUrl.AsArray();
            _prepareBatchJob.SampleSizes = sampleSizes;
            _prepareBatchJob.SerializedSampleSizes = serializedSampleSizes;
            _prepareBatchJob.Run(samples.Length, batchSize);

            if (output.Capacity < output.Length + totalSize[0])
                output.SetCapacity(output.Length + totalSize[0]);
            totalSize.Dispose();

            _serializeBatchJob.SerializedData = output.AsParallelWriter();
            _serializeBatchJob.Samples = samples;
            _serializeBatchJob.SampleTypeUrlBytes = sampleTypeUrl.AsArray();
            _serializeBatchJob.SampleSizes = sampleSizes;
            _serializeBatchJob.SerializedSampleSizes = serializedSampleSizes;
            _serializeBatchJob.Run(samples.Length, batchSize);
            
            serializedSampleSizes.Dispose();
            sampleSizes.Dispose();
            sampleTypeUrl.Dispose();
        }
    }
}
