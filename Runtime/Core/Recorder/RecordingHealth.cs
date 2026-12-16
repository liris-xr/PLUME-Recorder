using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PLUME.Core.Recorder
{
    /// <summary>
    /// What went wrong during a recording: the failures and data losses reported, and whether the record was closed
    /// cleanly. Kept for the application and logged (see <see cref="ErrorReporter"/>), never written in the record.
    /// Thread-safe: worker threads report through it too.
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

        // Null outside a recording: failures are not timed.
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

        /// <summary>Counts an occurrence of the failure.</summary>
        /// <param name="time">The record time of this occurrence, in nanoseconds, or null outside a recording.</param>
        /// <returns>Whether it is the first occurrence.</returns>
        internal bool Add(string key, string message, out ulong? time)
        {
            time = _record?.Time;

            lock (_issues)
            {
                if (_issueIndices.TryGetValue(key, out var index))
                {
                    var issue = _issues[index];
                    _issues[index] = new Issue(issue.Key, issue.Message, issue.Time, issue.Count + 1);
                    return false;
                }

                _issueIndices[key] = _issues.Count;
                _issues.Add(new Issue(key, message, time ?? 0, 1));
            }

            return true;
        }

        /// <summary>
        /// Sums up the recording's health in one log entry: each failure was logged in full at its first occurrence, its
        /// later occurrences only counted.
        /// </summary>
        internal string Summary()
        {
            var issues = Issues;
            var closing = ClosedCleanly
                ? "the record was closed cleanly"
                : "the record was not closed cleanly: its end may be missing";
            if (issues.Count == 0)
                return $"Recording health: no failure, {closing}.";

            var summary = new StringBuilder($"Recording health: {issues.Count} failure(s), {closing}.");
            foreach (var issue in issues)
            {
                var since = (issue.Time / 1e9).ToString("F3", CultureInfo.InvariantCulture);
                summary.Append($"\n- {issue.Key}: {issue.Count} time(s) since {since} s. {issue.Message}");
            }

            return summary.ToString();
        }

        /// <summary>Logs <see cref="Summary"/>, as an error if the record was not closed cleanly.</summary>
        internal void LogSummary()
        {
            var summary = Summary();
            if (!ClosedCleanly)
                Logger.LogError(summary);
            else if (Issues.Count > 0)
                Logger.LogWarning(summary);
            else
                Logger.Log(summary);
        }
    }
}
