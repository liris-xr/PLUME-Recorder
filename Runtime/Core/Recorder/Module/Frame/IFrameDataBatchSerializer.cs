using ProtoBurst;
using Unity.Collections;

namespace PLUME.Core.Recorder.Module.Frame
{
    public interface IFrameDataBatchSerializer<TU> where TU : unmanaged, IProtoBurstMessage
    {
        /// <summary>Appends the samples to <paramref name="output"/>, each as an entry of a frame's data.</summary>
        public void SerializeFrameDataBatch(NativeArray<TU> samples, NativeList<byte> output, int batchSize = 128);
    }
}