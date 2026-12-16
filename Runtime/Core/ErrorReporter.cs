using System;
using System.Globalization;
using System.Text;
using PLUME.Core.Recorder;
using UnityEngine;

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
        /// <param name="obj">The object that failed, if the failure is about one.</param>
        public static void Report(string key, string message, Exception exception, UnityEngine.Object obj = null)
        {
            if (!_health.Add(key, message, out var time))
                return;

            // One entry with everything needed to investigate: the later occurrences are only counted.
            Logger.LogError(Details(message, time, obj is null ? null : Describe(obj), exception));
        }

        /// <summary>
        /// Counts the warning in the health, and logs it unless a warning with the same key was already reported during
        /// this recording.
        /// </summary>
        public static void Warn(string key, string message)
        {
            if (_health.Add(key, message, out var time))
                Logger.LogWarning(Details(message, time, null, null));
        }

        /// <summary>
        /// The message, then what is known of the failure: the object it is about, the record time, and the exception
        /// with its stack trace.
        /// </summary>
        internal static string Details(string message, ulong? time, string objectDescription, Exception exception)
        {
            var details = new StringBuilder(message);
            if (objectDescription != null)
                details.Append("\nObject: ").Append(objectDescription);
            if (time.HasValue)
                details.Append("\nRecord time: ")
                    .Append((time.Value / 1e9).ToString("F3", CultureInfo.InvariantCulture)).Append(" s");
            details.Append("\nLater occurrences are only counted, in the recording health logged when it stops.");
            if (exception != null)
                details.Append('\n').Append(exception);
            return details.ToString();
        }

        /// <summary>
        /// Names an object in logs, e.g. "'Cameras/Screenshot Camera 6' (HDAdditionalCameraData) in scene
        /// 'SampleScene'". Main thread only: it reads the object's hierarchy.
        /// </summary>
        internal static string Describe(UnityEngine.Object obj)
        {
            if (obj == null)
                return "a destroyed object";

            var transform = obj switch
            {
                Component component => component.transform,
                GameObject go => go.transform,
                _ => null
            };

            if (transform == null)
                return $"'{obj.name}' ({obj.GetType().Name})";

            var path = transform.name;
            for (var parent = transform.parent; parent != null; parent = parent.parent)
                path = $"{parent.name}/{path}";

            return $"'{path}' ({obj.GetType().Name}) in scene '{transform.gameObject.scene.name}'";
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
