using PLUME.Core.Recorder.Module.Frame;
using Unity.Collections;

namespace Tests.Editor
{
    internal static class FrameDataTestUtils
    {
        /// <summary>Appends the module's frame data to <paramref name="output"/>, as the recorder writes it.</summary>
        public static void SerializeFrameDataTo(this IFrameDataRecorderModule module, FrameInfo frameInfo,
            NativeList<byte> output)
        {
            using var writer = new FrameDataWriter(Allocator.Persistent);
            module.SerializeFrameData(frameInfo, writer);
            writer.CopyTo(output);
        }
    }
}
