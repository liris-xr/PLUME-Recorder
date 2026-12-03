namespace PLUME.Core.Recorder.Module.Frame
{
    public interface IFrameDataRecorderModule : IRecorderModule
    {
        internal void BeforeEnqueueFrameData(FrameInfo frameInfo, RecorderContext ctx);
        
        /// <summary>
        /// Enqueues frame data for the given frame info. This method is called by the frame recorder module after
        /// all modules LateUpdate.
        /// </summary>
        /// <param name="frameInfo"></param>
        /// <param name="ctx"></param>
        internal void EnqueueFrameData(FrameInfo frameInfo, RecorderContext ctx);

        internal void AfterEnqueueFrameData(FrameInfo frameInfo, RecorderContext ctx);
        
        /// <summary>
        /// Serializes the frame data for the given frame info. This method is called by the frame recorder module
        /// serialization thread. **This method doesn't run on the main thread.**
        /// </summary>
        /// <param name="frameInfo">Frame info used know which frame data to serialize.</param>
        /// <param name="frameDataWriter">The writer to write frame data to.</param>
        internal void SerializeFrameData(FrameInfo frameInfo, FrameDataWriter frameDataWriter);

        /// <summary>
        /// Disposes the frame data collected but never serialized, e.g. because the module was disabled or the
        /// serialization thread failed. Called once serialization is complete.
        /// </summary>
        internal void DisposePendingFrameData();
        
        internal void FixedUpdate(ulong fixedDeltaTime, RecorderContext ctx);

        internal void EarlyUpdate(ulong deltaTime, RecorderContext ctx);

        internal void PreUpdate(ulong deltaTime, RecorderContext ctx);

        internal void Update(ulong deltaTime, RecorderContext ctx);

        internal void PreLateUpdate(ulong deltaTime, RecorderContext ctx);

        internal void PostLateUpdate(ulong deltaTime, RecorderContext ctx);
    }

    /// <summary>
    /// Records the data of the assets the record declares without a bundle path (see
    /// <see cref="Utils.SampleUtils.UnbundledAssetDeclared"/>): its frame data is collected after the other modules',
    /// so that the assets they declare in a frame are recorded in that frame.
    /// </summary>
    public interface IUnbundledAssetRecorderModule
    {
    }
}