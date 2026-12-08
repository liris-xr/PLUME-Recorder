using System.IO;
using System.Linq;

namespace PLUME.Core.Recorder.Writer
{
    /// <summary>
    /// The files of a record, all named alike: the record (.plm), its .meta, and the audio (.wav).
    /// </summary>
    public sealed class RecordFiles
    {
        public readonly string RecordPath;
        public readonly string MetaPath;
        public readonly string AudioPath;

        private RecordFiles(string basePath)
        {
            RecordPath = basePath + ".plm";
            MetaPath = RecordPath + ".meta";
            AudioPath = basePath + ".wav";
        }

        /// <summary>
        /// The files of a record in <paramref name="directory"/>, named after the record and its UTC start time, and
        /// suffixed when any of them exists already: a leftover file never splits a record across two names.
        /// </summary>
        internal static RecordFiles Create(RecordMetadata metadata, string directory)
        {
            var invalidChars = Path.GetInvalidFileNameChars();
            var safeName = new string(metadata.Name.Select(c => c == ' ' || invalidChars.Contains(c) ? '_' : c)
                .ToArray());
            var basePath = Path.Join(directory, $"{safeName}_{metadata.StartTime:yyyy-MM-ddTHH-mm-ss}Z");

            var files = new RecordFiles(basePath);
            for (var i = 1; files.AnyExists(); i++)
                files = new RecordFiles($"{basePath}_{i}");
            return files;
        }

        private bool AnyExists() => File.Exists(RecordPath) || File.Exists(MetaPath) || File.Exists(AudioPath);
    }
}
