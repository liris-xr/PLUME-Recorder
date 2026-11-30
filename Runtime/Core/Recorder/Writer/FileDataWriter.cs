using System;
using System.IO;
using Google.Protobuf;
using K4os.Compression.LZ4;
using K4os.Compression.LZ4.Internal;
using K4os.Compression.LZ4.Streams;
using PLUME.Sample;
using UnityEngine;

namespace PLUME.Core.Recorder.Writer
{
    // TODO: add metadata file
    // TODO: add delayed write
    // TODO: use memory mapped files
    public class FileDataWriter : IDataWriter, IDisposable
    {
        private readonly Stream _stream;
        private readonly Stream _metaStream;
        private readonly CodedOutputStream _metaCodedOutputStream;
        
        private readonly Sample.RecordMetadata _metadata;
        private readonly RecordMetrics _metrics;
        private readonly System.Diagnostics.Stopwatch _metaUpdateStopwatch = System.Diagnostics.Stopwatch.StartNew();
        
        public FileDataWriter(Record record)
        {
            var filePath = record.Metadata.GetFilePath(Application.persistentDataPath, ".plm");
            var metaFilePath = filePath + ".meta";
            
            Logger.Log($"Record will be saved to '{filePath}'.");

            PinnedMemory.MaxPooledSize = 0;

            if (Application.platform == RuntimePlatform.Android ||
                Application.platform == RuntimePlatform.IPhonePlayer ||
                Application.platform == RuntimePlatform.EmbeddedLinuxArm32 ||
                Application.platform == RuntimePlatform.QNXArm32)
            {
                LZ4Codec.Enforce32 = true;
            }
            else
            {
                LZ4Codec.Enforce32 = false;
            }

            _stream = LZ4Stream.Encode(File.Create(filePath), LZ4Level.L00_FAST);
            _metaStream = File.Create(metaFilePath);
            _metaCodedOutputStream = new CodedOutputStream(_metaStream);
            
            _metadata = record.Metadata.ToPayload();
            _metrics = new RecordMetrics
            {
                IsSequential = true
            };
            
            UpdateMetaFile();
        }

        public void WriteTimelessData(DataChunks dataChunks)
        {
            if (dataChunks.IsEmpty()) return;
            _stream.Write(dataChunks.GetDataSpan());
            _metrics.NSamples += (ulong)dataChunks.ChunksCount;
            UpdateMetaFileEverySecond();
        }

        public void WriteTimestampedData(DataChunksTimestamped dataChunks)
        {
            if (dataChunks.IsEmpty()) return;
            _stream.Write(dataChunks.GetDataSpan());
            // Samples recorded with a past timestamp (e.g. input events) can be written after later ones.
            _metrics.IsSequential &= dataChunks.Timestamps[0] >= _metrics.Duration;
            _metrics.Duration = Math.Max(_metrics.Duration, dataChunks.Timestamps[^1]);
            _metrics.NSamples += (ulong)dataChunks.ChunksCount;
            UpdateMetaFileEverySecond();
        }

        private void UpdateMetaFileEverySecond()
        {
            if (_metaUpdateStopwatch.ElapsedMilliseconds < 1000)
                return;

            _metaUpdateStopwatch.Restart();
            UpdateMetaFile();
        }

        // Overwritten in place, then truncated: a crash while writing never leaves an empty file. The content never
        // shrinks, as metrics only grow.
        private void UpdateMetaFile()
        {
            _metaStream.Position = 0;
            _metaCodedOutputStream.WriteLength(_metadata.CalculateSize());
            _metadata.WriteTo(_metaCodedOutputStream);
            _metaCodedOutputStream.WriteLength(_metrics.CalculateSize());
            _metrics.WriteTo(_metaCodedOutputStream);
            _metaCodedOutputStream.Flush();
            _metaStream.SetLength(_metaStream.Position);
            _metaStream.Flush();
        }

        public void Flush()
        {
            _stream.Flush();
            _metaStream.Flush();
            _metaCodedOutputStream.Flush();
        }

        public void Close()
        {
            UpdateMetaFile();
            _stream.Close();
            _metaStream.Close();
        }

        public void Dispose()
        {
            _stream.Dispose();
            _metaStream.Dispose();
            _metaCodedOutputStream.Dispose();
        }
    }
}