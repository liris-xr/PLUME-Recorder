using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Google.Protobuf;
using Google.Protobuf.Collections;
using PLUME.Base.Settings;
using PLUME.Core;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module;
using PLUME.Sample.LSL;
using ProtoBurst.Packages.ProtoBurst.Runtime;
using Unity.Collections;
using UnityEngine.Profiling;
using UnityEngine.Scripting;
using Logger = PLUME.Core.Logger;

namespace PLUME.Base.Module.LSL
{
    [Preserve]
    public class LslRecorderModule : RecorderModule
    {
        private readonly ILslStreamSource _source;

        private LslRecorderModuleSettings _settings;

        private SampleTypeUrl _streamSampleType;

        private readonly List<BufferedInlet> _resolvedStreams = new();

        // Streams no longer resolved, closed by the recorder thread, the only one pulling from them.
        private readonly List<BufferedInlet> _forgottenStreams = new();

        // A restarted source keeps its stream ID.
        private readonly Dictionary<string, uint> _streamIdsBySourceId = new();
        private Thread _streamResolverThread;
        private Thread _streamRecorderThread;

        // Reused for every sample, by the recorder thread only.
        private MemoryStream _tmpMemoryStream;
        private CodedOutputStream _tmpCodedOutputStream;

        // LSL local clock timestamp at the start of the recording
        private double _lslRecordingStartTime;

        public LslRecorderModule() : this(new LibLslStreamSource())
        {
        }

        internal LslRecorderModule(ILslStreamSource source)
        {
            _source = source;
        }

        protected override void OnCreate(RecorderContext ctx)
        {
            base.OnCreate(ctx);
            _settings = ctx.SettingsProvider.GetOrCreate<LslRecorderModuleSettings>();
            _streamSampleType = SampleTypeUrl.Alloc(StreamSample.Descriptor, Allocator.Persistent);
            _tmpMemoryStream = new MemoryStream();
            _tmpCodedOutputStream = new CodedOutputStream(_tmpMemoryStream);
        }

        protected override void OnDestroy(RecorderContext ctx)
        {
            base.OnDestroy(ctx);
            _streamSampleType.Dispose();
        }

        protected override void OnStartRecording(RecorderContext ctx)
        {
            base.OnStartRecording(ctx);
            _lslRecordingStartTime = _source.LocalClock();

            _streamResolverThread = new Thread(() => LslStreamResolverLoop(ctx))
            {
                Name = "LSL Stream Resolver"
            };
            _streamResolverThread.Start();

            _streamRecorderThread = new Thread(() => LslStreamRecorderLoop(ctx))
            {
                Name = "LSL Stream Recorder"
            };
            _streamRecorderThread.Start();
        }

        protected override void OnStopRecording(RecorderContext ctx)
        {
            base.OnStopRecording(ctx);
            // Threads are null when OnStartRecording failed before starting them. The recorder thread pulls the
            // samples left before exiting.
            _streamResolverThread?.Join();
            _streamResolverThread = null;
            _streamRecorderThread?.Join();
            _streamRecorderThread = null;

            foreach (var stream in _resolvedStreams.Concat(_forgottenStreams))
                stream.Close();

            _resolvedStreams.Clear();
            _forgottenStreams.Clear();
            _streamIdsBySourceId.Clear();
        }

        private void LslStreamRecorderLoop(RecorderContext ctx)
        {
            Profiler.BeginThreadProfiling("PLUME", "LslRecorderModule.StreamRecorder");

            var streams = new List<BufferedInlet>();
            bool recording;

            do
            {
                // Read before pulling: the last pass pulls everything received before the recording stopped.
                recording = ctx.IsRecording;

                lock (_resolvedStreams)
                {
                    foreach (var forgottenStream in _forgottenStreams)
                        forgottenStream.Close();

                    _forgottenStreams.Clear();
                    streams.Clear();
                    streams.AddRange(_resolvedStreams);
                }

                var pulledAny = false;
                foreach (var stream in streams)
                    pulledAny |= PullStream(stream, !recording, ctx);

                // Nothing received: the inlets buffer the samples meanwhile.
                if (!pulledAny && recording)
                    Thread.Sleep(1);
            } while (recording);

            Profiler.EndThreadProfiling();
        }

        // Whether samples were pulled. Samples that fail to be recorded are lost, but the thread must survive to
        // record the rest.
        private bool PullStream(BufferedInlet stream, bool lastPass, RecorderContext ctx)
        {
            var pulledAny = false;

            try
            {
                // Until the stream's full info and first clock offset are known, its samples wait in its inlet while
                // the other streams are pulled. The last pass waits for them.
                if (!stream.IsReadyToPull(lastPass))
                    return false;

                int nPulledSamples;
                while ((nPulledSamples = stream.PullChunk()) > 0)
                {
                    pulledAny = true;
                    RecordStreamSampleChunk(stream, nPulledSamples, stream.GetDataBuffer(),
                        stream.GetTimestampBuffer(), ctx);
                }
            }
            catch (Exception e)
            {
                ErrorReporter.Report($"{nameof(LslRecorderModule)}.{nameof(LslStreamRecorderLoop)}",
                    $"Failed to record samples of LSL stream {stream.Name}. They are lost, recording continues.", e);
            }

            return pulledAny;
        }

        private void LslStreamResolverLoop(RecorderContext ctx)
        {
            Profiler.BeginThreadProfiling("PLUME", "LslRecorderModule.StreamResolver");

            try
            {
                using var streamResolver = _source.CreateResolver(_settings.ResolverPredicate, _settings.ForgetAfter);

                // Stream ID should always start at 1 according to LSL documentation.
                // Otherwise the id is considered unset if it equals 0.
                var nextLslStreamId = 1u;

                var lastKnownUIDs = new HashSet<string>();
                var lastKnownSourceIds = new HashSet<string>();
                var forgottenStreamsByUid = new Dictionary<string, BufferedInlet>();

                while (ctx.IsRecording)
                {
                    // A failed resolution is retried at the next interval, the thread must survive to resolve new streams.
                    try
                    {
                        lastKnownUIDs.Clear();
                        lastKnownSourceIds.Clear();
                        forgottenStreamsByUid.Clear();

                        lock (_resolvedStreams)
                        {
                            foreach (var resolvedStream in _resolvedStreams)
                            {
                                lastKnownUIDs.Add(resolvedStream.Uid);
                                lastKnownSourceIds.Add(resolvedStream.SourceId);
                                forgottenStreamsByUid.Add(resolvedStream.Uid, resolvedStream);
                            }
                        }

                        foreach (var streamInfo in streamResolver.Results())
                        {
                            var streamSourceId = streamInfo.SourceId;
                            var streamUid = streamInfo.Uid;
                            var streamName = streamInfo.Name;

                            forgottenStreamsByUid.Remove(streamUid);

                            if (lastKnownUIDs.Contains(streamUid))
                                continue;

                            if (lastKnownSourceIds.Contains(streamSourceId) && !string.IsNullOrEmpty(streamSourceId))
                                continue;

                            // A stream that fails to open (e.g. unsupported format) must not prevent opening the others.
                            BufferedInlet bufferedInlet = null;
                            try
                            {
                                if (string.IsNullOrEmpty(streamSourceId) ||
                                    !_streamIdsBySourceId.TryGetValue(streamSourceId, out var streamId))
                                    streamId = nextLslStreamId++;

                                bufferedInlet = CreateBufferedInlet(streamInfo, streamId, _source);
                                if (!string.IsNullOrEmpty(streamSourceId))
                                    _streamIdsBySourceId[streamSourceId] = streamId;

                                Logger.Log($"Resolved new stream {streamName} with UID {streamUid} and source ID {streamSourceId}");
                                RecordOpenStream(bufferedInlet, ctx);
                            }
                            catch (Exception e)
                            {
                                bufferedInlet?.Close();
                                ErrorReporter.Report($"{nameof(LslRecorderModule)}.{nameof(RecordOpenStream)}",
                                    $"Failed to open LSL stream {streamName}. It is not recorded, retrying later.", e);
                                continue;
                            }

                            lock (_resolvedStreams)
                            {
                                _resolvedStreams.Add(bufferedInlet);
                            }
                        }

                        foreach (var (uid, forgottenStream) in forgottenStreamsByUid)
                        {
                            var sourceId = forgottenStream.SourceId;
                            var name = forgottenStream.Name;

                            lock (_resolvedStreams)
                            {
                                if (!string.IsNullOrEmpty(sourceId) &&
                                    _resolvedStreams.Any(s => s.Uid != uid && s.SourceId == sourceId))
                                    continue;

                                _resolvedStreams.Remove(forgottenStream);
                                _forgottenStreams.Add(forgottenStream);
                            }

                            Logger.Log($"Lost stream {name} with UID {uid} and source ID {sourceId}.");
                            RecordCloseStream(forgottenStream, ctx);
                        }
                    }
                    catch (Exception e)
                    {
                        ErrorReporter.Report($"{nameof(LslRecorderModule)}.{nameof(LslStreamResolverLoop)}",
                            "Failed to resolve LSL streams. Retrying at the next resolve interval.", e);
                    }

                    if (ctx.IsRecording)
                        Thread.Sleep(_settings.ResolveInterval);
                }
            }
            catch (Exception e)
            {
                ErrorReporter.Report($"{nameof(LslRecorderModule)}.{nameof(ContinuousResolver)}",
                    "Failed to create the LSL stream resolver. No new LSL stream will be recorded.", e);
            }
            finally
            {
                Profiler.EndThreadProfiling();
            }
        }

        private static BufferedInlet CreateBufferedInlet(ILslStreamInfo streamInfo, uint id, ILslStreamSource source)
        {
            var channelFormat = streamInfo.ChannelFormat;
            BufferedInlet bufferedInlet = channelFormat switch
            {
                channel_format_t.cf_float32 => new BufferedInlet<float>(streamInfo, id, source),
                channel_format_t.cf_double64 => new BufferedInlet<double>(streamInfo, id, source),
                channel_format_t.cf_string => new BufferedInlet<string>(streamInfo, id, source),
                channel_format_t.cf_int32 => new BufferedInlet<int>(streamInfo, id, source),
                channel_format_t.cf_int16 => new BufferedInlet<short>(streamInfo, id, source),
                channel_format_t.cf_int8 => new BufferedInlet<sbyte>(streamInfo, id, source),
                channel_format_t.cf_int64 => new BufferedInlet<long>(streamInfo, id, source),
                channel_format_t.cf_undefined => throw new Exception(
                    $"Unsupported channel format {channelFormat}"),
                _ => throw new ArgumentOutOfRangeException()
            };
            return bufferedInlet;
        }

        // Timeless: written again at the start of every segment, so that a record read from a keyframe has the
        // definition of its streams.
        private static void RecordOpenStream(BufferedInlet inlet, RecorderContext ctx)
        {
            var streamOpen = new StreamOpen { StreamId = inlet.StreamId, XmlHeader = inlet.InfoXml };
            ctx.CurrentRecord.RecordTimelessManagedSample(streamOpen);
        }

        private void RecordCloseStream(BufferedInlet inlet, RecorderContext ctx)
        {
            // We can't query the inlet time correction when closed.
            // So we assume that the stream is closed at the current recorder timestamp.
            var streamClose = new StreamClose { StreamId = inlet.StreamId };
            ctx.CurrentRecord.RecordTimestampedManagedSample(streamClose, ctx.CurrentRecord.Time);
        }

        private void RecordStreamSampleChunk(BufferedInlet inlet, int nSamples, Array channelValues,
            double[] sampleTimestamps, RecorderContext ctx)
        {
            var timeCorrection = inlet.TimeCorrection(out var timeCorrectionChanged);

            // Recorded before the samples using it, timestamped as the first one: readers can get the stream's own
            // timestamps back.
            if (timeCorrectionChanged)
            {
                var firstTimestamp = Math.Max(0, sampleTimestamps[0] + timeCorrection - _lslRecordingStartTime);
                ctx.CurrentRecord.RecordTimestampedManagedSample(
                    new StreamClockOffset { StreamId = inlet.StreamId, Offset = timeCorrection },
                    (ulong)(firstTimestamp * 1_000_000_000));
            }

            for (var i = 0; i < nSamples; i++)
            {
                // LSL timestamp corrected using the NTP protocol. Precision of these estimates should be below 1 ms.
                // Change the time referential so t=0 corresponds to the start of the recording.
                var lslCorrectedTimestamp = sampleTimestamps[i] + timeCorrection;

                // If the sample was emitted before starting the record, we discard it.
                if (lslCorrectedTimestamp - _lslRecordingStartTime < 0)
                    continue;

                // Convert the timestamp to nanoseconds
                var correctedTimestamp = (ulong)((lslCorrectedTimestamp - _lslRecordingStartTime) * 1_000_000_000);

                SetValues(inlet.Sample, inlet.ChannelFormat, channelValues, i * inlet.ChannelCount, inlet.ChannelCount);

                _tmpMemoryStream.Position = 0;
                _tmpMemoryStream.SetLength(0);
                inlet.Sample.WriteTo(_tmpCodedOutputStream);
                _tmpCodedOutputStream.Flush();
                var bytes = _tmpMemoryStream.GetBuffer().AsSpan(0, (int)_tmpMemoryStream.Length);
                ctx.CurrentRecord.RecordTimestampedSample(bytes, _streamSampleType, correctedTimestamp);
            }
        }

        // The channels of one pulled sample, in the values of the stream's format.
        private static void SetValues(StreamSample sample, channel_format_t format, Array channelValues, int offset,
            int count)
        {
            switch (format)
            {
                case channel_format_t.cf_float32:
                    Set((sample.FloatValues ??= new StreamSample.Types.RepeatedFloat()).Value,
                        (float[])channelValues, offset, count, value => value);
                    break;
                case channel_format_t.cf_double64:
                    Set((sample.DoubleValues ??= new StreamSample.Types.RepeatedDouble()).Value,
                        (double[])channelValues, offset, count, value => value);
                    break;
                case channel_format_t.cf_string:
                    Set((sample.StringValues ??= new StreamSample.Types.RepeatedString()).Value,
                        (string[])channelValues, offset, count, value => value);
                    break;
                case channel_format_t.cf_int8:
                    Set((sample.Int8Values ??= new StreamSample.Types.RepeatedInt8()).Value,
                        (sbyte[])channelValues, offset, count, value => value);
                    break;
                case channel_format_t.cf_int16:
                    Set((sample.Int16Values ??= new StreamSample.Types.RepeatedInt16()).Value,
                        (short[])channelValues, offset, count, value => value);
                    break;
                case channel_format_t.cf_int32:
                    Set((sample.Int32Values ??= new StreamSample.Types.RepeatedInt32()).Value,
                        (int[])channelValues, offset, count, value => value);
                    break;
                case channel_format_t.cf_int64:
                    Set((sample.Int64Values ??= new StreamSample.Types.RepeatedInt64()).Value,
                        (long[])channelValues, offset, count, value => value);
                    break;
                case channel_format_t.cf_undefined:
                    break;
                default:
                    throw new ArgumentOutOfRangeException();
            }
        }

        private static void Set<TChannel, TValue>(RepeatedField<TValue> values, TChannel[] channelValues, int offset,
            int count, Func<TChannel, TValue> convert)
        {
            values.Clear();
            for (var i = offset; i < offset + count; i++)
                values.Add(convert(channelValues[i]));
        }
    }
}