using PLUME.Base.Hooks;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Sample.Unity.Settings;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Scripting;
using static PLUME.Core.Utils.SampleUtils;

namespace PLUME.Base.Module.Unity
{
    [Preserve]
    public class RenderSettingsRecorderModule : FrameDataRecorderModule<RenderSettingsFrameData>
    {
        private RenderSettingsUpdate _renderSettingsUpdateSample;

        // HDRP sets the ambient settings at each sky update: only differing snapshots are recorded.
        private RenderSettingsUpdate _recorded;
        private bool _changed;

        protected override void OnCreate(RecorderContext ctx)
        {
            base.OnCreate(ctx);
            Subscribe<System.Action>(
                h => RenderSettingsHooks.OnRenderSettingsChanged += h,
                h => RenderSettingsHooks.OnRenderSettingsChanged -= h,
                () => _changed = true);
        }
        
        protected override void OnStartRecording(RecorderContext ctx)
        {
            base.OnStartRecording(ctx);

            SceneManager.sceneLoaded += OnLoadScene;
            SceneManager.sceneUnloaded += OnUnloadScene;
            
            RecordRenderSettingsUpdate(ctx);
        }

        protected override void OnStopRecording(RecorderContext ctx)
        {
            base.OnStopRecording(ctx);
            SceneManager.sceneLoaded -= OnLoadScene;
            SceneManager.sceneUnloaded -= OnUnloadScene;
            _recorded = null;
        }

        private void RecordRenderSettingsUpdate(RecorderContext ctx)
        {
            var safeRefProvider = ctx.SafeRefProvider;
            var s = new RenderSettingsUpdate();
            var skybox = safeRefProvider.GetOrCreateAssetSafeRef(RenderSettings.skybox);
            var sun = safeRefProvider.GetOrCreateComponentSafeRef(RenderSettings.sun);
            var customReflectionTexture = safeRefProvider.GetOrCreateAssetSafeRef(RenderSettings.customReflectionTexture);
            
            s.Skybox = ctx.GetAssetIdentifierPayload(skybox);
            s.Sun = ctx.GetComponentIdentifierPayload(sun);
            s.Fog = RenderSettings.fog;
            s.FogColor = RenderSettings.fogColor.ToPayload();
            s.FogMode = RenderSettings.fogMode.ToPayload();
            s.FogDensity = RenderSettings.fogDensity;
            s.FogStartDistance = RenderSettings.fogStartDistance;
            s.FogEndDistance = RenderSettings.fogEndDistance;
            s.AmbientLightColor = RenderSettings.ambientLight.ToPayload();
            s.AmbientEquatorColor = RenderSettings.ambientEquatorColor.ToPayload();
            s.AmbientGroundColor = RenderSettings.ambientGroundColor.ToPayload();
            s.AmbientSkyColor = RenderSettings.ambientSkyColor.ToPayload();
            s.AmbientIntensity = RenderSettings.ambientIntensity;
            s.AmbientMode = RenderSettings.ambientMode.ToPayload();
            s.AmbientProbe = RenderSettings.ambientProbe.ToPayload();
            s.CustomReflectionTexture = ctx.GetAssetIdentifierPayload(customReflectionTexture);
            s.DefaultReflectionMode = RenderSettings.defaultReflectionMode.ToPayload();
            s.DefaultReflectionResolution = RenderSettings.defaultReflectionResolution;
            s.ReflectionBounces = RenderSettings.reflectionBounces;
            s.ReflectionIntensity = RenderSettings.reflectionIntensity;
            s.HaloStrength = RenderSettings.haloStrength;
            s.FlareStrength = RenderSettings.flareStrength;
            s.FlareFadeSpeed = RenderSettings.flareFadeSpeed;
            s.SubtractiveShadowColor = RenderSettings.subtractiveShadowColor.ToPayload();

            if (s.Equals(_recorded))
                return;

            _recorded = s;
            _renderSettingsUpdateSample = s;
        }
        
        private void OnLoadScene(UnityEngine.SceneManagement.Scene scene, LoadSceneMode mode) => _changed = true;

        private void OnUnloadScene(UnityEngine.SceneManagement.Scene scene) => _changed = true;
        
        protected override void OnKeyframe(RecorderContext ctx)
        {
            base.OnKeyframe(ctx);
            _recorded = null;
            _changed = true;
        }

        protected override RenderSettingsFrameData CollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            // Several changes in a frame are recorded once.
            if (_changed)
            {
                _changed = false;
                RecordRenderSettingsUpdate(ctx);
            }

            var renderSettingsFrameData = RenderSettingsFrameData.Pool.Get();
            renderSettingsFrameData.SetRenderSettingsUpdateSample(_renderSettingsUpdateSample);
            return renderSettingsFrameData;
        }

        protected override void AfterCollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            base.AfterCollectFrameData(frameInfo, ctx);
            _renderSettingsUpdateSample = null;
        }
    }
}