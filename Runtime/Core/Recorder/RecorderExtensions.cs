using System;
using System.Threading.Tasks;
using Google.Protobuf;
using PLUME.Core.Hooks;
using PLUME.Core.Object.SafeRef;
using PLUME.Core.Recorder.Module;
using PLUME.Core.Recorder.Writer;
using PLUME.Core.Settings;
using ProtoBurst;
using UnityEngine;

namespace PLUME.Core.Recorder
{
    public sealed partial class PlumeRecorder
    {
        public static PlumeRecorder Instance { get; private set; }

        public static RecorderStatus Status => Instance._context.Status;

        public static bool IsRecording => Instance._context.Status is RecorderStatus.Recording;

        public static bool IsStopping => Instance._context.Status is RecorderStatus.Stopping;

        public static bool IsStopped => Instance._context.Status is RecorderStatus.Stopped;

        /// <summary>
        /// What went wrong during the current recording, or the last one once stopped, and whether its record was
        /// closed cleanly. Before the first recording, the failures of the recorder's initialization.
        /// </summary>
        public static RecordingHealth Health => ErrorReporter.Health;

        private static void CheckInstantiated()
        {
            if (Instance == null)
                throw new InvalidOperationException("PLUME recorder instance is not created yet.");
        }

        public static void StartRecording(string name, string extraMetadata = "")
        {
            CheckInstantiated();
            Instance.StartRecordingInternal(name, extraMetadata);
        }

        public static async Task StopRecording()
        {
            CheckInstantiated();
            await Instance.StopRecordingInternal();
        }

        public static void ForceStopRecording()
        {
            CheckInstantiated();
            Instance.ForceStopRecordingInternal();
        }

        public static void RecordMarker(string label)
        {
            CheckInstantiated();
            Instance.RecordMarkerInternal(label);
        }

        public static void RecordTimestampedManagedSample(IMessage sample)
        {
            CheckInstantiated();
            Instance.RecordTimestampedManagedSampleInternal(sample);
        }

        public static void RecordTimestampedSample<T>(T sample) where T : unmanaged, IProtoBurstMessage
        {
            CheckInstantiated();
            Instance.RecordTimestampedSampleInternal(sample);
        }

        /// <summary>
        /// Records a sample written again at the start of every keyframe segment (see <see cref="Record"/>).
        /// </summary>
        public static void RecordTimelessManagedSample(IMessage sample)
        {
            CheckInstantiated();
            Instance.RecordTimelessManagedSampleInternal(sample);
        }

        /// <inheritdoc cref="RecordTimelessManagedSample"/>
        public static void RecordTimelessSample<T>(T sample) where T : unmanaged, IProtoBurstMessage
        {
            CheckInstantiated();
            Instance.RecordTimelessSampleInternal(sample);
        }

        public static void StartRecordingGameObject(GameObject go, bool markCreated = true)
        {
            CheckInstantiated();
            Instance._context.StartRecordingGameObjectInternal(go, markCreated);
        }

        public static void StopRecordingGameObject(GameObject go, bool markDestroyed = true)
        {
            CheckInstantiated();
            Instance._context.StopRecordingGameObjectInternal(go, markDestroyed);
        }

        /// <summary>
        /// Instantiates the recorder instance after the assemblies are loaded by the application.
        /// This method is called automatically by the application.
        /// Recorder modules are found by scanning all the assemblies and are instantiated using their default constructor.
        /// </summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        internal static void Instantiate()
        {
            var objSafeRefProvider = new SafeRefProvider();
            var recorderModules = RecorderModuleManager.InstantiateRecorderModulesFromAllAssemblies();
            var settingsProvider = new FileSettingsProvider();
            var recorderContext =
                new RecorderContext(Array.AsReadOnly(recorderModules), objSafeRefProvider, settingsProvider);

            HookErrors.Reporter = (key, message, exception) => ErrorReporter.Report(key, message, exception);
            var instance = new PlumeRecorder(recorderContext, record => new FileDataWriter(record));
            Instance = instance;
            recorderContext.CallModules(nameof(IRecorderModule.Create), (module, ctx) => module.Create(ctx),
                includeUninitialized: true);

            Application.wantsToQuit += instance.OnApplicationWantsToQuit;
            Application.quitting += OnQuitting;

            // Without domain reload (Enter Play Mode Options), this runs again at each play: each instance unsubscribes
            // and disposes only itself.
            void OnQuitting()
            {
                Application.quitting -= OnQuitting;
                Application.wantsToQuit -= instance.OnApplicationWantsToQuit;
                instance.OnApplicationQuitting();
                instance.Dispose();
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        internal static void OnSceneLoaded()
        {
            Instance.Awake();
        }
    }
}