namespace PLUME.Core.Recorder.Module.Frame
{
    /// <summary>
    /// The frame data of a module recording its samples directly in the record, which still needs the frame
    /// callbacks (e.g. keyframes).
    /// </summary>
    public sealed class NoFrameData : IFrameData
    {
        public void Serialize(FrameDataWriter frameDataWriter)
        {
        }

        public void Dispose()
        {
        }
    }
}
