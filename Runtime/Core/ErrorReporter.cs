using System;
using PLUME.Core.Recorder;

namespace PLUME.Core
{
    /// <summary>
    /// Reports failures caught at the recorder's exception boundaries to the health of the recording. Each distinct
    /// failure is logged once per recording, so that an error raised every frame (or for every object) does not flood
    /// the console. Thread-safe: worker threads report through it too.
    /// </summary>
    internal static class ErrorReporter
    {
        // Before the first recording, holds the failures of the recorder's initialization.
        private static volatile RecordingHealth _health = new(null);

        /// <summary>The health of the current recording, or of the last one once stopped.</summary>
        public static RecordingHealth Health => _health;

        /// <summary>
        /// Counts the failure in the health, and logs the exception unless a failure with the same key was already
        /// reported during this recording.
        /// </summary>
        /// <param name="key">Identifies the failure site, e.g. the module and the phase that failed.</param>
        /// <param name="message">Explains the consequence of the failure for the recording.</param>
        /// <param name="exception">The caught exception.</param>
        public static void Report(string key, string message, Exception exception)
        {
            if (!_health.Add(key, message))
                return;

            Logger.LogError(message);
            Logger.LogException(exception);
        }

        /// <summary>
        /// Counts the warning in the health, and logs it unless a warning with the same key was already reported during
        /// this recording.
        /// </summary>
        public static void Warn(string key, string message)
        {
            if (_health.Add(key, message))
                Logger.LogWarning(message);
        }

        /// <summary>
        /// Reports failures to the given health from now on, so that each recording logs and keeps its own failures.
        /// </summary>
        public static void Reset(RecordingHealth health)
        {
            _health = health;
        }
    }
}
