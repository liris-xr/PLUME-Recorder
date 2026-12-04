using System;
using System.IO;
using System.Linq;
using Google.Protobuf.WellKnownTypes;
using PLUME.Sample;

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

        /// <summary>The application recorded, and the system running it, when the recording started.</summary>
        public readonly ApplicationInfo ApplicationInfo;

        public readonly SystemInfo SystemInfo;

        public RecordMetadata(string name, string extraMetadata, DateTime dateTime)
        {
            if (dateTime.Kind != DateTimeKind.Utc)
                throw new ArgumentException("DateTime must be in UTC.", nameof(dateTime));

            Name = name;
            ExtraMetadata = extraMetadata;
            StartTime = dateTime;
            ApplicationInfo = GetApplicationInfo();
            SystemInfo = GetSystemInfo();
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
                RecorderVersion = PlumeRecorder.Version.Clone(),
                Application = ApplicationInfo,
                System = SystemInfo
            };
        }

        private static ApplicationInfo GetApplicationInfo() => new()
        {
            ProductName = UnityEngine.Application.productName,
            Version = UnityEngine.Application.version,
            UnityVersion = UnityEngine.Application.unityVersion,
            Platform = UnityEngine.Application.platform.ToString(),
#if ENABLE_IL2CPP
            ScriptingBackend = "IL2CPP",
#elif ENABLE_MONO
            ScriptingBackend = "Mono",
#endif
            InputTestFramework = AppDomain.CurrentDomain.GetAssemblies()
                .Any(assembly => assembly.GetName().Name == "Unity.InputSystem.TestFramework")
        };

        // Not SystemInfo.deviceName nor deviceUniqueIdentifier: they name or identify the machine.
        private static SystemInfo GetSystemInfo() => new()
        {
            OperatingSystem = UnityEngine.SystemInfo.operatingSystem,
            DeviceModel = UnityEngine.SystemInfo.deviceModel,
            ProcessorType = UnityEngine.SystemInfo.processorType,
            ProcessorCount = UnityEngine.SystemInfo.processorCount,
            ProcessorFrequency = UnityEngine.SystemInfo.processorFrequency,
            SystemMemorySize = UnityEngine.SystemInfo.systemMemorySize,
            GraphicsDeviceName = UnityEngine.SystemInfo.graphicsDeviceName,
            GraphicsDeviceVendor = UnityEngine.SystemInfo.graphicsDeviceVendor,
            GraphicsDeviceType = UnityEngine.SystemInfo.graphicsDeviceType.ToString(),
            GraphicsDeviceVersion = UnityEngine.SystemInfo.graphicsDeviceVersion,
            GraphicsMemorySize = UnityEngine.SystemInfo.graphicsMemorySize
        };
    }
}
