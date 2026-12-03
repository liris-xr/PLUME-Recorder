using System;
using System.IO;
using Google.Protobuf;
using K4os.Compression.LZ4;
using K4os.Compression.LZ4.Internal;
using K4os.Compression.LZ4.Streams;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Sample;
using UnityEngine;

namespace PLUME.Core.Recorder.Writer
{
    /// <summary>
    /// Writes the record as LZ4 frames, one per keyframe segment: a reader can decode it from the offset of any
    /// keyframe, listed in the metrics of the .meta file.
    /// </summary>
    public class FileDataWriter : IDataWriter
    {
        private const LZ4Level CompressionLevel = LZ4Level.L00_FAST;

        private readonly Record _record;
        private readonly Stream _file;
        // LZ4 frame of the current segment.
        private Stream _stream;
        private readonly Stream _metaStream;

        // Written again at the start of each segment: metadata and settings needed to read from any keyframe. Declarations
        // are not, thousands in large scenes: the bulk of a keyframe.
        private readonly MemoryStream _timelessData = new();
        private readonly CodedOutputStream _metaCodedOutputStream;
        
        private readonly Sample.RecordMetadata _metadata;
        private readonly RecordMetrics _metrics;
        private readonly System.Diagnostics.Stopwatch _metaUpdateStopwatch = System.Diagnostics.Stopwatch.StartNew();

        // The current keyframe segment, whose sizes are measured to space keyframes.
        private long _segmentOffset;
        private ulong _keyframeTimestamp;
        private bool _keyframeMeasured = true;
        
        public FileDataWriter(Record record)
        {
            _record = record;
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

            _file = File.Create(filePath);
            try
            {
                _stream = LZ4Stream.Encode(_file, CompressionLevel, leaveOpen: true);
                _metaStream = File.Create(metaFilePath);
            }
            catch
            {
                // The writer is not created: nothing else would close the record file.
                _file.Dispose();
                throw;
            }
            _metaCodedOutputStream = new CodedOutputStream(_metaStream);
            
            _metadata = record.Metadata.ToPayload();
            _metrics = new RecordMetrics
            {
                IsSequential = true
            };
            
            UpdateMetaFile();
        }

        // Not repeated at each segment: readers read every declaration of the record first.
        public void WriteDeclarations(DataChunks dataChunks)
        {
            if (dataChunks.IsEmpty()) return;
            _stream.Write(dataChunks.GetDataSpan());
            UpdateMetaFileEverySecond();
        }

        public void WriteTimelessData(DataChunks dataChunks)
        {
            if (dataChunks.IsEmpty()) return;
            _stream.Write(dataChunks.GetDataSpan());
            _timelessData.Write(dataChunks.GetDataSpan());
            UpdateMetaFileEverySecond();
        }

        public void WriteTimestampedData(DataChunksTimestamped dataChunks)
        {
            if (dataChunks.IsEmpty()) return;

            // Chunks are sorted by timestamp: a keyframe's segment starts with the first chunk not before it.
            var start = 0;
            while (_record.TryPeekKeyframe(out var keyframe))
            {
                var end = start;
                while (end < dataChunks.ChunksCount && dataChunks.Timestamps[end] < keyframe.Timestamp)
                    end++;

                if (end == dataChunks.ChunksCount)
                    break;

                Write(dataChunks, start, end);
                StartSegment(keyframe);
                _record.RemoveKeyframe();
                start = end;
            }

            Write(dataChunks, start, dataChunks.ChunksCount);

            // Samples recorded with a past timestamp (e.g. input events) can be written after later ones.
            _metrics.IsSequential &= dataChunks.Timestamps[0] >= _metrics.Duration;
            _metrics.Duration = Math.Max(_metrics.Duration, dataChunks.Timestamps[^1]);
            UpdateMetaFileEverySecond();
        }

        private void Write(DataChunksTimestamped dataChunks, int start, int end)
        {
            if (end <= start)
                return;

            _stream.Write(dataChunks.GetDataSpan(start, end - start));

            // Sizes without the data the LZ4 frame still buffers: less than a block. The keyframe is measured once its
            // frame is written, which can come after samples of later frames, slower to serialize.
            for (var i = start; i < end && !_keyframeMeasured; i++)
            {
                if (dataChunks.Timestamps[i] != _keyframeTimestamp)
                    continue;

                _record.SetKeyframeSize(_file.Position - _segmentOffset);
                _keyframeMeasured = true;
            }

            _record.SetSegmentSize(_file.Position - _segmentOffset);
        }

        // The first keyframe starts at the beginning of the file, with the samples recorded before any frame.
        private void StartSegment(FrameInfo keyframe)
        {
            ulong offset = 0;
            if (_metrics.Keyframes.Count > 0)
            {
                // Ends the LZ4 frame, written to the file before the .meta lists the next one: after a crash, every
                // listed segment starts within the file.
                _stream.Dispose();
                _file.Flush();
                offset = (ulong)_file.Position;
                _stream = LZ4Stream.Encode(_file, CompressionLevel, leaveOpen: true);
                _stream.Write(_timelessData.GetBuffer(), 0, (int)_timelessData.Length);
            }

            _metrics.Keyframes.Add(new Sample.Keyframe
                { Timestamp = keyframe.Timestamp, FrameNumber = keyframe.FrameNumber, Offset = offset });

            _segmentOffset = (long)offset;
            _keyframeTimestamp = keyframe.Timestamp;
            _keyframeMeasured = false;
            _record.SetKeyframeSize(long.MaxValue);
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

        // On application pause, after which the application can be killed.
        public void Flush()
        {
            _stream.Flush();
            _file.Flush();
            UpdateMetaFile();
        }

        public void Close()
        {
            UpdateMetaFile();
            _stream.Close();
            _file.Close();
            _metaStream.Close();
        }
    }
}