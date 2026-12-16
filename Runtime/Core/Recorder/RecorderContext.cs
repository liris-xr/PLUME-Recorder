using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using PLUME.Base.Hooks;
using PLUME.Core.Object.SafeRef;
using PLUME.Core.Recorder.Module;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Core.Settings;
using UnityEngine;
using UnityEngine.Pool;

namespace PLUME.Core.Recorder
{
    public partial class RecorderContext
    {
        public readonly ReadOnlyCollection<IRecorderModule> Modules;
        public readonly SafeRefProvider SafeRefProvider;
        public readonly ISettingsProvider SettingsProvider;
        
        // Volatile: worker threads (e.g. audio, LSL) poll it to know when the recording ends.
        private volatile RecorderStatus _status = RecorderStatus.Stopped;

        public RecorderStatus Status
        {
            get => _status;
            internal set
            {
                var wasRecording = IsRecording;
                _status = value;
                if (IsRecording == wasRecording)
                    return;

                // Subscribed while recording only: a stopped recorder leaves no handler behind.
                if (IsRecording)
                {
                    ObjectHooks.OnBeforeDestroyed += OnBeforeDestroyed;
                    GameObjectHooks.OnComponentAdded += OnComponentAdded;
                }
                else
                {
                    ObjectHooks.OnBeforeDestroyed -= OnBeforeDestroyed;
                    GameObjectHooks.OnComponentAdded -= OnComponentAdded;
                }
            }
        }

        public bool IsRecording => Status == RecorderStatus.Recording;
        public Record CurrentRecord { get; internal set; }
        internal ModuleFaults Faults { get; } = new();

        // Of the modules, looked through for every recorded object.
        private readonly IObjectRecorderModule[] _objectRecorderModules;

        // The object recorder modules recording each type of object, found once per type: a hook event reaches only
        // them, rather than every module checking it.
        private readonly Dictionary<Type, IObjectRecorderModule[]> _objectRecorderModulesByType = new();

        // Of the modules, given the unbundled assets the record declares.
        private readonly IUnbundledAssetRecorderModule[] _unbundledAssetRecorderModules;

        private bool _destroyedObjectsSweepRequested;

        /// <summary>
        /// Whether the given module should record: the recorder is recording and the module was not disabled after
        /// a failure. Module event handlers (hooks, Unity callbacks) must check this rather than
        /// <see cref="IsRecording"/>, so that a disabled module stops recording from them too.
        /// </summary>
        public bool IsRecordingWith(IRecorderModule module)
        {
            return IsRecording && !Faults.IsDisabled(module);
        }

        public RecorderContext(ReadOnlyCollection<IRecorderModule> modules, SafeRefProvider safeRefProvider, ISettingsProvider settingsProvider)
        {
            Modules = modules;
            _objectRecorderModules = modules.OfType<IObjectRecorderModule>().ToArray();
            _unbundledAssetRecorderModules = modules.OfType<IUnbundledAssetRecorderModule>().ToArray();
            SafeRefProvider = safeRefProvider;
            SettingsProvider = settingsProvider;
        }

        /// <summary>
        /// Tries to get a module of the specified type. If the module is found, it is returned through the out parameter and the method returns true.
        /// Note that this is a linear search. If you need to get a module multiple times, consider caching the result.
        /// </summary>
        /// <param name="module">The module of the specified type, if found.</param>
        /// <typeparam name="T">The type of the module to get.</typeparam>
        /// <returns>True if the module is found, false otherwise.</returns>
        public bool TryGetRecorderModule<T>(out T module) where T : IRecorderModule
        {
            var recorderModule = Modules.OfType<T>();
            module = recorderModule.FirstOrDefault();
            return module != null;
        }

        /// <summary>
        /// Calls a lifecycle method on every module. This is the exception boundary between the recorder and its
        /// modules: a module that throws is disabled and the remaining modules are still called.
        /// </summary>
        /// <param name="phase">Name of the lifecycle method, used to report failures.</param>
        /// <param name="call">Calls the lifecycle method on the given module.</param>
        /// <param name="includeUninitialized">Whether to also call modules that failed to initialize, e.g. to let
        /// them release what they allocated before failing.</param>
        internal void CallModules(string phase, Action<IRecorderModule, RecorderContext> call,
            bool includeUninitialized = false)
        {
            // A module failing before any recording started is not initialized, so it is never started.
            var disablesPermanently = phase is nameof(IRecorderModule.Create) or nameof(IRecorderModule.Awake);

            foreach (var module in Modules)
            {
                if (!includeUninitialized && Faults.IsDisabledPermanently(module))
                    continue;

                try
                {
                    call(module, this);
                }
                catch (Exception e)
                {
                    Faults.Disable(module, phase, e, disablesPermanently);
                }
            }
        }
        
        internal void StartRecordingGameObjectInternal(GameObject go, bool markCreated = true)
        {
            using var _ = ListPool<Component>.Get(out var tmpComponents);
            go.GetComponentsInChildren(true, tmpComponents);

            foreach (var component in tmpComponents)
            {
                var componentSafeRef = SafeRefProvider.GetOrCreateComponentSafeRef(component);

                // Start recording nested GameObjects. This also applies to the given GameObject itself.
                if (component is Transform)
                {
                    StartRecordingObjectInternal(componentSafeRef.GameObjectSafeRef, markCreated);
                }

                StartRecordingObjectInternal(componentSafeRef, markCreated);
            }
        }

        internal void StopRecordingGameObjectInternal(GameObject go, bool markDestroyed = true)
        {
            using var _ = ListPool<Component>.Get(out var tmpComponents);
            go.GetComponentsInChildren(true, tmpComponents);

            foreach (var component in tmpComponents)
            {
                var componentSafeRef = SafeRefProvider.GetOrCreateComponentSafeRef(component);
                StopRecordingObjectInternal(componentSafeRef, markDestroyed);

                // Stop recording nested GameObjects. This also applies to the given GameObject itself.
                if (component is Transform)
                {
                    StopRecordingObjectInternal(componentSafeRef.GameObjectSafeRef, markDestroyed);
                }
            }
        }

        /// <summary>
        /// Asks for <see cref="StopRecordingDestroyedObjects"/> before the frame data is collected, e.g. when a module
        /// notices an object destroyed without the hooks seeing it.
        /// </summary>
        internal void RequestDestroyedObjectsSweep()
        {
            _destroyedObjectsSweepRequested = true;
        }

        internal void StopRecordingDestroyedObjectsIfRequested()
        {
            if (_destroyedObjectsSweepRequested)
                StopRecordingDestroyedObjects();
        }

        /// <summary>
        /// Objects destroyed without the hooks seeing it (scene unload, engine, unhooked code) are still recorded:
        /// stops recording them, marked destroyed. Visits every recorded object: only run when some were destroyed.
        /// </summary>
        internal void StopRecordingDestroyedObjects()
        {
            _destroyedObjectsSweepRequested = false;

            foreach (var module in _objectRecorderModules)
            {
                if (Faults.IsDisabled(module))
                    continue;

                try
                {
                    module.StopRecordingDestroyedObjects(this);
                }
                catch (System.Exception e)
                {
                    ModuleFaults.ReportObjectFailure(module, nameof(StopRecordingDestroyedObjects), e);
                }
            }
        }

        internal void StartRecordingObjectInternal(IObjectSafeRef objectSafeRef, bool markCreated) =>
            StartRecordingObject(_objectRecorderModules, objectSafeRef, markCreated);

        internal void StopRecordingObjectInternal(IObjectSafeRef objectSafeRef, bool markDestroyed) =>
            StopRecordingObject(_objectRecorderModules, objectSafeRef, markDestroyed);

        private void StartRecordingObject(IObjectRecorderModule[] modules, IObjectSafeRef objectSafeRef,
            bool markCreated)
        {
            foreach (var module in modules)
            {
                if (!Faults.IsDisabled(module))
                    module.StartRecordingObject(objectSafeRef, markCreated, this);
            }
        }

        private void StopRecordingObject(IObjectRecorderModule[] modules, IObjectSafeRef objectSafeRef,
            bool markDestroyed)
        {
            foreach (var module in modules)
            {
                if (!Faults.IsDisabled(module))
                    module.StopRecordingObject(objectSafeRef, markDestroyed, this);
            }
        }

        // Missing scripts are notified as null components.
        private void OnComponentAdded(GameObject go, Component component)
        {
            if (!IsRecording || component is null)
                return;

            var modules = GetObjectRecorderModules(component.GetType());
            if (modules.Length > 0)
                StartRecordingObject(modules, SafeRefProvider.GetOrCreateComponentSafeRef(component), true);
        }

        private void OnBeforeDestroyed(UnityEngine.Object obj, bool immediate)
        {
            if (!IsRecording || obj is null)
                return;

            // Only game objects and components have modules.
            var modules = GetObjectRecorderModules(obj.GetType());
            if (modules.Length == 0)
                return;

            var objSafeRef = obj is GameObject go
                ? (IObjectSafeRef)SafeRefProvider.GetOrCreateGameObjectSafeRef(go)
                : SafeRefProvider.GetOrCreateComponentSafeRef((Component)obj);
            StopRecordingObject(modules, objSafeRef, true);
        }

        private IObjectRecorderModule[] GetObjectRecorderModules(Type objectType)
        {
            if (!_objectRecorderModulesByType.TryGetValue(objectType, out var modules))
            {
                modules = _objectRecorderModules.Where(module => module.ObjectType.IsAssignableFrom(objectType))
                    .ToArray();
                _objectRecorderModulesByType[objectType] = modules;
            }

            return modules;
        }
    }
}