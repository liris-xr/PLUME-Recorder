using System;
using System.IO;
using System.Linq;
using Google.Protobuf.WellKnownTypes;

namespace PLUME.Core.Recorder
{
    public readonly struct RecordMetadata
    {
        public readonly string Name;
        public readonly string ExtraMetadata;

        /// <summary>
        /// Absolute UTC time at which the recording started. This *should not* be used for timestamping samples because
        /// of the low time resolution (second), use <see cref="Record.Time"/> instead for nanosecond resolution.
        /// </summary>
        public readonly DateTime StartTime;

        public RecordMetadata(string name, string extraMetadata, DateTime dateTime)
        {
            if (dateTime.Kind != DateTimeKind.Utc)
                throw new ArgumentException("DateTime must be in UTC.", nameof(dateTime));

            Name = name;
            ExtraMetadata = extraMetadata;
            StartTime = dateTime;
        }

        /// <summary>
        /// The path of a file of the record in <paramref name="directory"/>, named after the record and its UTC start
        /// time, and suffixed when the file already exists.
        /// </summary>
        public string GetFilePath(string directory, string extension)
        {
            var invalidChars = Path.GetInvalidFileNameChars();
            var safeName = new string(Name.Select(c => c == ' ' || invalidChars.Contains(c) ? '_' : c).ToArray());
            var baseName = $"{safeName}_{StartTime:yyyy-MM-ddTHH-mm-ss}Z";

            var path = Path.Join(directory, baseName + extension);
            for (var i = 1; File.Exists(path); i++)
                path = Path.Join(directory, $"{baseName}_{i}{extension}");
            return path;
        }

        public Sample.RecordMetadata ToPayload()
        {
            return new Sample.RecordMetadata
            {
                Name = Name,
                ExtraMetadata = ExtraMetadata,
                StartTime = Timestamp.FromDateTime(StartTime),
                RecorderVersion = PlumeRecorder.Version.Clone()
            };
        }
    }
}