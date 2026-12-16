using System;
using System.Collections.Generic;
using PLUME.Sample.Common;

namespace PLUME.Core.Recorder
{
    /// <summary>
    /// What went wrong during a recording: the failures and data losses reported, and whether the record was closed
    /// cleanly. Each failure is also recorded in the record, at its first occurrence, as a marker labelled
    /// "[PLUME] key: message". Thread-safe: worker threads report through it too.
    /// </summary>
    public sealed class RecordingHealth
    {
        /// <summary>A failure site and how often it failed.</summary>
        public readonly struct Issue
        {
            /// <summary>
            /// Where it failed: the module or part of the recorder, then the phase, e.g.
            /// "TransformRecorderModule.Update".
            /// </summary>
            public readonly string Key;

            /// <summary>The consequence for the record.</summary>
            public readonly string Message;

            /// <summary>Record time of the first occurrence, in nanoseconds.</summary>
            public readonly ulong Time;

            /// <summary>How many times it failed during the recording.</summary>
            public readonly int Count;

            internal Issue(string key, string message, ulong time, int count)
            {
                Key = key;
                Message = message;
                Time = time;
                Count = count;
            }
        }

        // Null outside a recording: failures are not timed nor recorded.
        private readonly Record _record;
        private readonly List<Issue> _issues = new();
        private readonly Dictionary<string, int> _issueIndices = new();
        private volatile bool _closedCleanly;

        internal RecordingHealth(Record record)
        {
            _record = record;
        }

        /// <summary>The failures, in the order they first occurred.</summary>
        public IReadOnlyList<Issue> Issues
        {
            get
            {
                lock (_issues)
                    return _issues.ToArray();
            }
        }

        /// <summary>
        /// Whether the end of the record was written and its files closed. False while recording, and if writing the
        /// end or closing a file failed.
        /// </summary>
        public bool ClosedCleanly => _closedCleanly;

        internal void MarkClosedCleanly() => _closedCleanly = true;

        /// <summary>
        /// Counts an occurrence of the failure, and records it as a marker if it is the first.
        /// </summary>
        /// <returns>Whether it is the first occurrence.</returns>
        internal bool Add(string key, string message)
        {
            var time = _record?.Time ?? 0;

            lock (_issues)
            {
                if (_issueIndices.TryGetValue(key, out var index))
                {
                    var issue = _issues[index];
                    _issues[index] = new Issue(issue.Key, issue.Message, issue.Time, issue.Count + 1);
                    return false;
                }

                _issueIndices[key] = _issues.Count;
                _issues.Add(new Issue(key, message, time, 1));
            }

            // Reports come from exception boundaries, which must not throw.
            try
            {
                _record?.RecordTimestampedManagedSample(new Marker { Label = $"[PLUME] {key}: {message}" }, time);
            }
            catch (Exception e)
            {
                Logger.LogException(e);
            }

            return true;
        }
    }
}
