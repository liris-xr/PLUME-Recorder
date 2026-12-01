using System;
using UnityEngine;

namespace PLUME.Core
{
    /// <summary>Logs through Unity's logger, prefixed with [PLUME].</summary>
    internal static class Logger
    {
        private static readonly UnityEngine.Logger UnityLogger = new(new LogHandler());

        public static void Log(object message) => UnityLogger.Log(LogType.Log, message);

        public static void LogWarning(object message) => UnityLogger.Log(LogType.Warning, message);

        public static void LogError(object message) => UnityLogger.Log(LogType.Error, message);

        public static void LogException(Exception exception) => UnityLogger.LogException(exception);

        private class LogHandler : ILogHandler
        {
            private const string Prefix = "<color=#3498db>[PLUME]</color> ";
            
            public void LogFormat(LogType logType, UnityEngine.Object context, string format, params object[] args)
            {
                Debug.unityLogger.logHandler.LogFormat(logType, context, Prefix + format, args);
            }

            public void LogException(Exception exception, UnityEngine.Object context)
            {
                Debug.unityLogger.logHandler.LogException(exception, context);
            }
        }
    }
}