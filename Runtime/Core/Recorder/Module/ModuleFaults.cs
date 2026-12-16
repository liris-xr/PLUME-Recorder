using System;
using System.Collections.Generic;

namespace PLUME.Core.Recorder.Module
{
    /// <summary>
    /// Isolates recorder modules from each other: a module that throws is disabled instead of aborting the
    /// recording, and the other modules keep recording. Thread-safe: the serialization thread reports faults too.
    /// </summary>
    internal sealed class ModuleFaults
    {
        // Value is true when the module stays disabled across recordings (it failed to initialize). Copy-on-write:
        // read on every hook call and frame, without locking, while faults are rare. Never mutated once published.
        private volatile Dictionary<IRecorderModule, bool> _disabledModules = new();

        private readonly object _writeLock = new();

        /// <summary>
        /// Whether the module is disabled and must not be called for the rest of the recording.
        /// </summary>
        public bool IsDisabled(IRecorderModule module)
        {
            return _disabledModules.ContainsKey(module);
        }

        /// <summary>
        /// Whether the module failed to initialize, in which case it is never started.
        /// </summary>
        public bool IsDisabledPermanently(IRecorderModule module)
        {
            return _disabledModules.TryGetValue(module, out var permanently) && permanently;
        }

        /// <summary>
        /// Disables a module that threw, and logs the failure.
        /// </summary>
        /// <param name="module">The module that threw.</param>
        /// <param name="phase">The module method that threw, e.g. "StartRecording".</param>
        /// <param name="exception">The caught exception.</param>
        /// <param name="permanently">True if the module failed to initialize and must not be used again.</param>
        public void Disable(IRecorderModule module, string phase, Exception exception, bool permanently = false)
        {
            lock (_writeLock)
            {
                var disabledModules = new Dictionary<IRecorderModule, bool>(_disabledModules);
                disabledModules.TryGetValue(module, out var wasPermanent);
                disabledModules[module] = wasPermanent || permanently;
                _disabledModules = disabledModules;
            }

            var moduleName = module.GetType().Name;
            var scope = permanently ? "for the rest of the session" : "until the end of the recording";
            ErrorReporter.Report($"{moduleName}.{phase}",
                $"{moduleName} failed during {phase} and is disabled {scope}. Other modules keep recording.",
                exception);
        }

        /// <summary>
        /// Logs a failure that only affects one object. The module stays enabled and skips that object.
        /// </summary>
        /// <param name="obj">The object that failed, named in the log.</param>
        public static void ReportObjectFailure(IRecorderModule module, string phase, Exception exception,
            UnityEngine.Object obj = null)
        {
            var moduleName = module.GetType().Name;
            ErrorReporter.Report($"{moduleName}.{phase}",
                $"{moduleName} failed during {phase} for an object. That object is skipped, the module keeps recording.",
                exception, obj);
        }

        /// <summary>
        /// Re-enables the modules disabled during the previous recording, keeping those that failed to initialize
        /// disabled and reporting them again: the new record lacks their data too.
        /// </summary>
        internal void ResetForNewRecording()
        {
            var permanentlyDisabled = new Dictionary<IRecorderModule, bool>();
            lock (_writeLock)
            {
                foreach (var (module, permanently) in _disabledModules)
                {
                    if (permanently)
                        permanentlyDisabled[module] = true;
                }

                _disabledModules = permanentlyDisabled;
            }

            foreach (var module in permanentlyDisabled.Keys)
            {
                var moduleName = module.GetType().Name;
                ErrorReporter.Warn($"{moduleName}.Disabled",
                    $"{moduleName} failed to initialize and is disabled: it records nothing.");
            }
        }
    }
}
