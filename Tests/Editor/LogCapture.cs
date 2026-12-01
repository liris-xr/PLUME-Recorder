using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Tests.Editor
{
    /// <summary>
    /// Collects the logs while alive instead of printing them, for tests of what the recorder reports.
    /// </summary>
    internal sealed class LogCapture : ILogHandler, IDisposable
    {
        private readonly ILogHandler _previous = Debug.unityLogger.logHandler;

        public readonly List<string> Messages = new();

        public LogCapture() => Debug.unityLogger.logHandler = this;

        public void LogFormat(LogType logType, Object context, string format, params object[] args) =>
            Messages.Add(string.Format(format, args));

        public void LogException(Exception exception, Object context) => Messages.Add(exception.Message);

        public void Dispose() => Debug.unityLogger.logHandler = _previous;
    }
}
