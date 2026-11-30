using PLUME.Base.Hooks;
using PLUME.Core;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Sample.Unity;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Scripting;
using static PLUME.Core.Utils.SampleUtils;
using LightmapData = PLUME.Sample.Unity.LightmapData;

namespace PLUME.Base.Module.Unity.Lightmaps
{
    [Preserve]
    public class LightmapsRecorderModule : FrameDataRecorderModule<LightmapsFrameData>
    {
        private LightmapsUpdate _lightmapsUpdateSample;
        private RecorderContext _ctx;
        private bool _changed;

        protected override void OnCreate(RecorderContext ctx)
        {
            base.OnCreate(ctx);
            RenderSettingsHooks.OnLightmapSettingsChanged += () => _changed = true;
        }

        protected override void OnStartRecording(RecorderContext ctx)
        {
            base.OnStartRecording(ctx);
            _ctx = ctx;
            SceneManager.sceneLoaded += OnLoadScene;
            SceneManager.sceneUnloaded += OnUnloadScene;
            RecordLightmapsUpdate(ctx);
        }

        protected override void OnStopRecording(RecorderContext ctx)
        {
            base.OnStopRecording(ctx);
            SceneManager.sceneLoaded -= OnLoadScene;
            SceneManager.sceneUnloaded -= OnUnloadScene;
        }

        private void OnLoadScene(UnityEngine.SceneManagement.Scene scene,
            UnityEngine.SceneManagement.LoadSceneMode mode) => OnSceneChanged();

        private void OnUnloadScene(UnityEngine.SceneManagement.Scene scene) => OnSceneChanged();

        // Called from SceneManager events: an exception escaping it would skip the application's own subscribers.
        private void OnSceneChanged()
        {
            if (!_ctx.IsRecordingWith(this))
                return;

            try
            {
                RecordLightmapsUpdate(_ctx);
            }
            catch (System.Exception e)
            {
                ErrorReporter.Report($"{nameof(LightmapsRecorderModule)}.{nameof(OnSceneChanged)}",
                    "Failed to record the lightmaps after a scene change. They may be outdated in the record.", e);
            }
        }

        private void RecordLightmapsUpdate(RecorderContext ctx)
        {
            // TODO: only record the diff instead of the whole Lightmaps
            var safeRefProvider = ctx.SafeRefProvider;
            var s = new LightmapsUpdate();

            s.LightmapsMode = LightmapSettings.lightmapsMode.ToPayload();

            foreach (var lightmap in LightmapSettings.lightmaps)
            {
                var lightmapColorTexture = safeRefProvider.GetOrCreateAssetSafeRef(lightmap.lightmapColor);
                var lightmapDirTexture = safeRefProvider.GetOrCreateAssetSafeRef(lightmap.lightmapDir);
                var lightmapShadowMaskTexture = safeRefProvider.GetOrCreateAssetSafeRef(lightmap.shadowMask);

                var lightmapDataSample = new LightmapData
                {
                    LightmapColorTexture = GetAssetIdentifierPayload(lightmapColorTexture),
                    LightmapDirTexture = GetAssetIdentifierPayload(lightmapDirTexture),
                    LightmapShadowMaskTexture = GetAssetIdentifierPayload(lightmapShadowMaskTexture)
                };
                s.LightmapsData.Add(lightmapDataSample);
            }

            s.LightProbes = GetAssetIdentifierPayload(safeRefProvider.GetOrCreateAssetSafeRef(LightmapSettings.lightProbes));

            _lightmapsUpdateSample = s;
        }

        protected override void OnKeyframe(RecorderContext ctx)
        {
            base.OnKeyframe(ctx);
            _changed = true;
        }

        protected override LightmapsFrameData CollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            // Several changes in a frame are recorded once.
            if (_changed)
            {
                _changed = false;
                RecordLightmapsUpdate(ctx);
            }

            var lightmapsFrameData = LightmapsFrameData.Pool.Get();
            lightmapsFrameData.SetLightmapsUpdateSample(_lightmapsUpdateSample);
            return lightmapsFrameData;
        }

        protected override void AfterCollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            base.AfterCollectFrameData(frameInfo, ctx);
            _lightmapsUpdateSample = null;
        }
    }
}