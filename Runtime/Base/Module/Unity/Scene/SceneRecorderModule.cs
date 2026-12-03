using System.Collections.Generic;
using PLUME.Base.Hooks;
using PLUME.Core;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Core.Scripts;
using PLUME.Core.Utils;
using PLUME.Sample.Unity;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Scripting;
using UnityRuntimeGuid;
using LoadSceneMode = UnityEngine.SceneManagement.LoadSceneMode;

namespace PLUME.Base.Module.Unity.Scene
{
    [Preserve]
    public class SceneRecorderModule : FrameDataRecorderModule<SceneFrameData>
    {
        private UnityEngine.SceneManagement.Scene? _lastActiveScene;
        private readonly List<UnityEngine.SceneManagement.Scene> _loadedScenes = new();
        private readonly Dictionary<UnityEngine.SceneManagement.Scene, SceneIdentifier> _cachedSceneIdentifiers = new();

        private readonly List<LoadScene> _loadSceneSamples = new();
        private readonly List<UnloadScene> _unloadSceneSamples = new();
        private ChangeActiveScene _changeActiveSceneSample;

        private UnityEngine.GameObject _dontDestroyOnLoadHandle;
        private readonly List<UnityEngine.GameObject> _roots = new();

        private RecorderContext _ctx;

        protected override void OnStartRecording(RecorderContext ctx)
        {
            base.OnStartRecording(ctx);
            _ctx = ctx;

            SceneManager.sceneLoaded += OnSceneLoaded;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
            SceneManager.activeSceneChanged += OnActiveSceneChanged;
            SceneManagerHooks.OnSceneCreated += OnSceneCreated;

            _dontDestroyOnLoadHandle = new UnityEngine.GameObject("DontDestroyOnLoadHandle");
            Object.DontDestroyOnLoad(_dontDestroyOnLoadHandle);
            OnLoadScene(_dontDestroyOnLoadHandle.scene, LoadSceneMode.Additive, ctx);
            
            for (var sceneIdx = 0; sceneIdx < SceneManager.sceneCount; ++sceneIdx)
            {
                var scene = SceneManager.GetSceneAt(sceneIdx);
                var loadMode = SceneManager.sceneCount > 1 ? LoadSceneMode.Additive : LoadSceneMode.Single;
                if (scene.isLoaded)
                    OnLoadScene(scene, loadMode, ctx);
            }

            RecordChangeActiveScene(SceneManager.GetActiveScene(), ctx);
        }

        protected override void OnStopRecording(RecorderContext ctx)
        {
            base.OnStopRecording(ctx);

            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            SceneManager.activeSceneChanged -= OnActiveSceneChanged;
            SceneManagerHooks.OnSceneCreated -= OnSceneCreated;

            _loadedScenes.Clear();
            _lastActiveScene = null;
            _cachedSceneIdentifiers.Clear();

            if (_dontDestroyOnLoadHandle != null)
                Object.Destroy(_dontDestroyOnLoadHandle);
            _dontDestroyOnLoadHandle = null;
        }

        protected override SceneFrameData CollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            var sceneFrameData = SceneFrameData.Pool.Get();
            sceneFrameData.AddLoadSceneSamples(_loadSceneSamples);
            sceneFrameData.AddUnloadSceneSamples(_unloadSceneSamples);
            sceneFrameData.SetChangeActiveSceneSample(_changeActiveSceneSample);
            return sceneFrameData;
        }

        // A reader starting from the keyframe has not seen the scenes loaded.
        protected override void OnKeyframe(RecorderContext ctx)
        {
            base.OnKeyframe(ctx);

            foreach (var scene in _loadedScenes)
            {
                // A scene loaded in this frame is already recorded loaded.
                if (_cachedSceneIdentifiers.TryGetValue(scene, out var sceneIdentifier) &&
                    !_loadSceneSamples.Exists(sample => sample.Scene.RuntimeId == sceneIdentifier.RuntimeId))
                    _loadSceneSamples.Add(new LoadScene
                        { Scene = sceneIdentifier, Mode = LoadSceneMode.Additive.ToPayload() });
            }

            if (_lastActiveScene.HasValue)
                RecordChangeActiveScene(_lastActiveScene.Value, ctx);
        }

        protected override void AfterCollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            base.AfterCollectFrameData(frameInfo, ctx);
            _loadSceneSamples.Clear();
            _unloadSceneSamples.Clear();
            _changeActiveSceneSample = null;
        }

        // The SceneManager handlers below are called by Unity: an exception escaping them would skip the
        // application's own subscribers to the same event.
        private void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, LoadSceneMode mode)
        {
            if (!_ctx.IsRecordingWith(this))
                return;

            try
            {
                OnLoadScene(scene, mode, _ctx);
            }
            catch (System.Exception e)
            {
                ErrorReporter.Report($"{nameof(SceneRecorderModule)}.{nameof(OnSceneLoaded)}",
                    "Failed to record a scene load. The scene may be missing from the record.", e);
            }
        }

        private void OnSceneCreated(UnityEngine.SceneManagement.Scene scene)
        {
            if (!_ctx.IsRecordingWith(this))
                return;

            OnLoadScene(scene, LoadSceneMode.Additive, _ctx);
        }

        private void OnSceneUnloaded(UnityEngine.SceneManagement.Scene scene)
        {
            if (!_ctx.IsRecordingWith(this))
                return;

            try
            {
                OnUnloadScene(scene, _ctx);
            }
            catch (System.Exception e)
            {
                ErrorReporter.Report($"{nameof(SceneRecorderModule)}.{nameof(OnSceneUnloaded)}",
                    "Failed to record a scene unload. The scene may remain loaded in the record.", e);
            }
        }

        private void OnActiveSceneChanged(UnityEngine.SceneManagement.Scene oldActive,
            UnityEngine.SceneManagement.Scene newActive)
        {
            if (!_ctx.IsRecordingWith(this))
                return;

            try
            {
                OnChangeActiveScene(oldActive, newActive, _ctx);
            }
            catch (System.Exception e)
            {
                ErrorReporter.Report($"{nameof(SceneRecorderModule)}.{nameof(OnActiveSceneChanged)}",
                    "Failed to record an active scene change. The record may show the wrong active scene.", e);
            }
        }

        private void OnLoadScene(UnityEngine.SceneManagement.Scene scene, LoadSceneMode mode, RecorderContext ctx)
        {
            RecordLoadScene(scene, mode, ctx);

            if (!_loadedScenes.Contains(scene))
                _loadedScenes.Add(scene);

            if (SceneManager.GetActiveScene() != scene || _lastActiveScene == scene)
                return;

            RecordChangeActiveScene(scene, ctx);
            _lastActiveScene = scene;
        }

        private void OnUnloadScene(UnityEngine.SceneManagement.Scene scene, RecorderContext ctx)
        {
            RecordUnloadScene(scene, ctx);
            _loadedScenes.Remove(scene);

            if (SceneManager.GetActiveScene() == _lastActiveScene)
                return;

            _lastActiveScene = SceneManager.GetActiveScene();
            RecordChangeActiveScene(_lastActiveScene.Value, ctx);
        }

        private void OnChangeActiveScene(UnityEngine.SceneManagement.Scene oldActive,
            UnityEngine.SceneManagement.Scene newActive, RecorderContext ctx)
        {
            // As OnChangeActiveScene is fired before OnLoadScene, we make sure that the scene is already loaded to record
            // this change. Otherwise it means that this is called by a scene being loaded in single mode, thus the event
            // is recorded by the OnLoadScene event.
            if (!_loadedScenes.Contains(newActive))
                return;

            if (newActive == _lastActiveScene) return;
            RecordChangeActiveScene(newActive, ctx);
            _lastActiveScene = newActive;
        }

        private void RecordLoadScene(UnityEngine.SceneManagement.Scene scene, LoadSceneMode mode, RecorderContext ctx)
        {
            var sceneIdentifier = SampleUtils.GetSceneIdentifierPayload(scene);

            _cachedSceneIdentifiers[scene] = sceneIdentifier;

            var loadSceneSample = new LoadScene
            {
                Scene = sceneIdentifier,
                Mode = mode.ToPayload()
            };

            _loadSceneSamples.Add(loadSceneSample);

            scene.GetRootGameObjects(_roots);
            foreach (var root in _roots)
                StartRecordingSceneObjects(root.transform, ctx);
            _roots.Clear();
        }

        // The object with the objects under it, unless it is the recorder's or the engine's (unsaved in the editor, which
        // scene scans skip, e.g. HDRP's hidden ones): then only the objects under it that are not.
        private void StartRecordingSceneObjects(UnityEngine.Transform t, RecorderContext ctx)
        {
            var go = t.gameObject;
            if ((go.hideFlags & HideFlags.DontSaveInEditor) == 0 && !IsRecorderObject(go))
            {
                ctx.StartRecordingGameObjectInternal(go);
                return;
            }

            for (var i = 0; i < t.childCount; i++)
                StartRecordingSceneObjects(t.GetChild(i), ctx);
        }

        // The recorder's own objects: its scene objects (GUID registry), and the ones it creates while recording.
        private bool IsRecorderObject(UnityEngine.GameObject go) =>
            go == _dontDestroyOnLoadHandle || go.TryGetComponent<SceneGuidRegistry>(out _) ||
            go.TryGetComponent<ApplicationPauseDetector>(out _);

        private void RecordUnloadScene(UnityEngine.SceneManagement.Scene scene, RecorderContext ctx)
        {
            if (!_cachedSceneIdentifiers.TryGetValue(scene, out var sceneIdentifier)) return;

            var unloadSceneSample = new UnloadScene
            {
                Scene = sceneIdentifier
            };

            _unloadSceneSamples.Add(unloadSceneSample);

            // The scene's objects are already destroyed when it is notified as unloaded.
            ctx.StopRecordingDestroyedObjects();
        }

        private void RecordChangeActiveScene(UnityEngine.SceneManagement.Scene scene, RecorderContext ctx)
        {
            if (!_cachedSceneIdentifiers.TryGetValue(scene, out var sceneIdentifier)) return;

            var changeActiveScene = new ChangeActiveScene
            {
                Scene = sceneIdentifier
            };

            _changeActiveSceneSample = changeActiveScene;
        }
    }
}