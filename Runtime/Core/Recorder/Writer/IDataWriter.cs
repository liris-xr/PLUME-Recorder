namespace PLUME.Core.Recorder.Writer
{
    public interface IDataWriter
    {
        public void WriteTimelessData(DataChunks dataChunks);

        /// <summary>Writes declarations, timeless samples written once (not repeated like the other ones).</summary>
        public void WriteDeclarations(DataChunks dataChunks);

        public void WriteTimestampedData(DataChunksTimestamped dataChunks);

        void Flush();

        public void Close();
    }
}