using System.Collections.Generic;
using System.Linq;
using Empty = Google.Protobuf.WellKnownTypes.Empty;
using NUnit.Framework;
using PLUME.Base.Module.Unity.Animators;
using PLUME.Base.Module.Unity.Camera;
using PLUME.Base.Module.Unity.GameObject;
using PLUME.Base.Module.Unity.Light;
using PLUME.Base.Module.Unity.Renderer;
using PLUME.Base.Module.Unity.LODGroups;
using PLUME.Base.Module.Unity.Materials;
using PLUME.Base.Module.Unity.MeshFilter;
using PLUME.Base.Module.Unity.Renderer.SpriteRenderer;
#if PHYSICS_ENABLED
using PLUME.Base.Module.Unity.Colliders;
#endif
#if PARTICLE_SYSTEM_ENABLED
using PLUME.Base.Module.Unity.Particles;
#endif
#if CORE_RP_ENABLED
using PLUME.Base.Module.Unity.Volume;
#endif
using PLUME.Base.Module.Unity.Common;
using PLUME.Base.Module.Unity.UI.CanvasRenderer;
using PLUME.Base.Module.Unity.UI.Graphics.Text;
using PLUME.Core.Object.SafeRef;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Core.Settings;
using PLUME.Sample.Unity.UI;
using Unity.Collections;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Tests.HooksFixture;
using Fixture = Tests.HooksFixture.HooksFixture;

namespace Tests.Editor
{
    /// <summary>
    /// State changed where no hook runs (Unity's own packages, the window being resized) must be recorded by polling.
    /// This editor assembly is not hooked: its calls are made as Unity's packages make them.
    /// </summary>
    [TestFixture]
    public class PolledStateRecorderModuleTests
    {
        private RecorderContext _ctx;
        private IRecorderModule _module;
        private NativeList<byte> _out;
        private GameObject _go;
        private int _frame;

        [TearDown]
        public void TearDown()
        {
            _module.StopRecording(_ctx);
            _ctx.Status = RecorderStatus.Stopped;
            _module.Destroy(_ctx);
            _out.Dispose();
            Object.DestroyImmediate(_go);
        }

        [Test]
        public void LegacyTextChangedOutsideHooks_IsRecorded()
        {
            var text = Record<UnityEngine.UI.Text>(new TextRecorderModule());

            Assert.That(RunFrame(), Is.GreaterThan(0), "Creation should be recorded.");
            Assert.That(RunFrame(), Is.Zero);

            text.text = "changed";
            Assert.That(RunFrame(), Is.GreaterThan(0), "Text change should be recorded.");

            text.fontSize += 2;
            Assert.That(RunFrame(), Is.GreaterThan(0), "Font size change should be recorded.");

            Assert.That(RunFrame(), Is.Zero);
        }

        [Test]
        public void SlowChange_IsRecordedOnceItExceedsTheTolerance()
        {
            var canvasRenderer = Record<CanvasRenderer>(new CanvasRendererRecorderModule());
            RunFrame();

            var recordedFrames = 0;
            for (var i = 1; i <= 3; i++)
            {
                canvasRenderer.SetColor(new Color(1, 1, 1, 1 - i * StateDiff.Epsilon / 2));
                if (RunFrame() > 0)
                    recordedFrames++;
            }

            Assert.That(recordedFrames, Is.EqualTo(1), "Changes below the tolerance should accumulate until recorded.");
        }

        [Test]
        public void ChangeToAndFromNaN_IsRecorded()
        {
            var canvasRenderer = Record<CanvasRenderer>(new CanvasRendererRecorderModule());
            RunFrame();

            canvasRenderer.SetColor(new Color(float.NaN, 1, 1, 1));
            Assert.That(RunFrame(), Is.GreaterThan(0), "A change to NaN should be recorded.");
            Assert.That(RunFrame(), Is.Zero);

            canvasRenderer.SetColor(Color.white);
            Assert.That(RunFrame(), Is.GreaterThan(0), "A change from NaN should be recorded.");
        }

        [Test]
        public void Frame_WritesDestructionsThenCreationsThenUpdates()
        {
            var destroyed = Record<CanvasRenderer>(new CanvasRendererRecorderModule());
            RunFrame();

            var created = new GameObject("created").AddComponent<CanvasRenderer>();
            try
            {
                ((IObjectRecorderModule)_module).StartRecordingObject(
                    _ctx.SafeRefProvider.GetOrCreateComponentSafeRef(created), true, _ctx);
                StopRecording(destroyed);

                Assert.That(RunFrameSampleTypes(), Is.EqualTo(new[]
                    { nameof(CanvasRendererDestroy), nameof(CanvasRendererCreate), nameof(CanvasRendererUpdate) }));
            }
            finally
            {
                Object.DestroyImmediate(created.gameObject);
            }
        }

        [Test]
        public void CameraOutputSizeChange_IsRecorded()
        {
            var camera = Record<Camera>(new CameraRecorderModule());

            Assert.That(RunFrame(), Is.GreaterThan(0), "Creation should be recorded.");
            Assert.That(RunFrame(), Is.Zero);

            camera.rect = new Rect(0, 0, 0.5f, 0.5f);
            Assert.That(RunFrame(), Is.GreaterThan(0), "Output size change should be recorded.");

            Assert.That(RunFrame(), Is.Zero);
        }

        [Test]
        public void SpriteColorChange_IsRecorded()
        {
            var sprite = Record<SpriteRenderer>(new SpriteRendererPropertiesRecorderModule());

            Assert.That(RunFrame(), Is.GreaterThan(0), "Creation should be recorded.");
            Assert.That(RunFrame(), Is.Zero);

            Fixture.SetSpriteColor(sprite, Color.red);
            Assert.That(RunFrame(), Is.GreaterThan(0), "Color change should be recorded.");

            Assert.That(RunFrame(), Is.Zero);
        }

        [Test]
        public void ChangeOfNotAnimatedComponent_IsOnlyReadWhenNotified()
        {
            var sprite = Record<SpriteRenderer>(new SpriteRendererPropertiesRecorderModule());
            RunFrame();

            // This assembly is not hooked: the change is not notified, and the sprite is not polled.
            sprite.color = Color.red;
            Assert.That(RunFrame(), Is.Zero);
        }

        [Test]
        public void ChangeOfAnimatedComponent_IsRecorded()
        {
            var sprite = Record<SpriteRenderer>(new SpriteRendererPropertiesRecorderModule(), animated: true);
            RunFrame();

            // Unnotified, as an animator's writes: the sprite is polled as it can be animated.
            sprite.color = Color.red;
            Assert.That(RunFrame(), Is.GreaterThan(0));
        }

        [Test]
        public void LODsChange_IsRecorded()
        {
            var group = Record<LODGroup>(new LODGroupRecorderModule());

            Assert.That(RunFrame(), Is.GreaterThan(0), "Creation should be recorded.");
            Assert.That(RunFrame(), Is.Zero);

            Fixture.SetLODs(group, new[] { new LOD(0.5f, new Renderer[0]) });
            Assert.That(RunFrame(), Is.GreaterThan(0), "LODs change should be recorded.");

            Assert.That(RunFrame(), Is.Zero);
        }

#if PARTICLE_SYSTEM_ENABLED
        [Test]
        public void ParticleSystemPlayAndPause_AreRecorded()
        {
            var system = Record<ParticleSystem>(new ParticleSystemRecorderModule());
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            Assert.That(RunFrame(), Is.GreaterThan(0), "Creation should be recorded.");
            Assert.That(RunFrame(), Is.Zero);

            system.Play();
            Assert.That(RunFrame(), Is.GreaterThan(0), "Play should be recorded.");
            Assert.That(RunFrame(), Is.Zero, "A playing system records nothing.");

            system.Pause();
            Assert.That(RunFrame(), Is.GreaterThan(0), "Pause should be recorded.");
            Assert.That(RunFrame(), Is.Zero);
        }
#endif

#if PHYSICS_ENABLED
        [Test]
        public void ColliderChange_IsRecorded()
        {
            var collider = Record<BoxCollider>(new BoxColliderRecorderModule());

            Assert.That(RunFrame(), Is.GreaterThan(0), "Creation should be recorded.");
            Assert.That(RunFrame(), Is.Zero);

            Fixture.SetSize(collider, Vector3.one * 2);
            Assert.That(RunFrame(), Is.GreaterThan(0), "Shape change should be recorded.");

            Fixture.SetTrigger(collider, true);
            Assert.That(RunFrame(), Is.GreaterThan(0), "Shared property change should be recorded.");

            Assert.That(RunFrame(), Is.Zero);
        }
#endif

        [Test]
        public void ChangeOfComponentUnderIdleAnimator_IsOnlyReadWhenNotified()
        {
            StartRecording(new SpriteRendererPropertiesRecorderModule(), animated: false);
            _go.AddComponent<Animator>();
            var sprite = _go.AddComponent<SpriteRenderer>();
            var safeRef = _ctx.SafeRefProvider.GetOrCreateComponentSafeRef(sprite);
            ((IObjectRecorderModule)_module).StartRecordingObject(safeRef, true, _ctx);
            RunFrame();

            // An animator without controller nor playables writes nothing: the sprite is not polled.
            sprite.color = Color.red;
            Assert.That(RunFrame(), Is.Zero);
        }

        [Test]
        public void ChangeOfComponentUnderAnimatorAddedLater_IsRecorded()
        {
            var sprite = Record<SpriteRenderer>(new SpriteRendererPropertiesRecorderModule());
            RunFrame();

            Fixture.AddAnimator(_go);
            _go.GetComponent<Animator>().runtimeAnimatorController = CreateEmptyController();
            sprite.color = Color.red;
            Assert.That(RunFrame(), Is.GreaterThan(0));
        }

        [Test]
        public void RendererOfATypeWithoutModule_IsRecorded()
        {
            var renderer = Record<BillboardRenderer>(new RendererRecorderModule());

            Assert.That(RunFrame(), Is.GreaterThan(0), "Shared properties should be recorded.");
            Assert.That(RunFrame(), Is.Zero);

            Fixture.SetShadowCastingMode(renderer, UnityEngine.Rendering.ShadowCastingMode.TwoSided);
            Assert.That(RunFrame(), Is.GreaterThan(0), "Shadow casting change should be recorded.");
            Assert.That(RunFrame(), Is.Zero);
        }

        [Test]
        public void ChangeOfAnimatedRenderer_IsRecorded()
        {
            var renderer = Record<MeshRenderer>(new RendererRecorderModule(), animated: true);
            RunFrame();

            renderer.receiveShadows = !renderer.receiveShadows;
            Assert.That(RunFrame(), Is.GreaterThan(0));
            Assert.That(RunFrame(), Is.Zero);
        }

        [Test]
        public void MaterialsGeneratedByTheEngine_AreNotRecorded()
        {
            var renderer = Record<MeshRenderer>(new RendererRecorderModule());
            var shader = Shader.Find("Hidden/InternalErrorShader");
            var generated = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            var asset = new Material(shader);
            RunFrame();

            try
            {
                Fixture.SetSharedMaterial(renderer, generated);
                Assert.That(RunFrame(), Is.Zero, "A generated material should not be recorded.");

                Fixture.SetSharedMaterial(renderer, asset);
                Assert.That(RunFrame(), Is.GreaterThan(0), "A material asset should be recorded.");
            }
            finally
            {
                Object.DestroyImmediate(generated);
                Object.DestroyImmediate(asset);
            }
        }

        [Test]
        public void ChangeOfAnimatedLight_IsRecorded()
        {
            var light = Record<Light>(new LightRecorderModule(), animated: true);
            RunFrame();
            Assert.That(RunFrame(), Is.Zero);

            light.intensity = 3;
            Assert.That(RunFrame(), Is.GreaterThan(0));
            Assert.That(RunFrame(), Is.Zero);
        }

        [Test]
        public void ActivationOfAnimatedGameObject_IsRecorded()
        {
            StartRecording(new GameObjectRecorderModule(), animated: false);
            var safeRef = _ctx.SafeRefProvider.GetOrCreateGameObjectSafeRef(_go);
            ((IObjectRecorderModule)_module).StartRecordingObject(safeRef, true, _ctx);
            RunFrame();

            Fixture.AddAnimator(_go);
            _go.GetComponent<Animator>().runtimeAnimatorController = CreateEmptyController();
            Assert.That(RunFrame(), Is.Zero);

            // Unnotified, as an animation writing m_IsActive.
            _go.SetActive(false);
            Assert.That(RunFrame(), Is.GreaterThan(0));
            Assert.That(RunFrame(), Is.Zero);
        }

        // The poll compares with the state the hook recorded: an animator starting later records it no second time.
        [Test]
        public void HookedActivation_IsNotRecordedAgainWhenAnimated()
        {
            StartRecording(new GameObjectRecorderModule(), animated: false);
            var animator = _go.AddComponent<Animator>();
            var child = new GameObject("child");
            child.transform.SetParent(_go.transform);
            ((IObjectRecorderModule)_module).StartRecordingObject(
                _ctx.SafeRefProvider.GetOrCreateGameObjectSafeRef(child), true, _ctx);
            RunFrame();

            Fixture.SetActiveThroughMethodGroup(child, false);
            Assert.That(RunFrame(), Is.GreaterThan(0));

            animator.runtimeAnimatorController = CreateEmptyController();
            Assert.That(RunFrame(), Is.Zero);
        }

        // E.g. destroyed by the engine or by code the hooks do not see, as this assembly's.
        [Test]
        public void RuntimeMeshDestroyedWithoutHook_IsRecordedDestroyed()
        {
            StartRecording(new MeshRecorderModule(), animated: false);
            var mesh = Fixture.CreateMesh(new[] { Vector3.zero, Vector3.up, Vector3.right });
            Assert.That(RunFrameSampleTypes(), Does.Contain(nameof(PLUME.Sample.Unity.MeshCreate)));

            Object.DestroyImmediate(mesh);
            Assert.That(RunFrameSampleTypes(), Is.EqualTo(new[] { nameof(PLUME.Sample.Unity.MeshDestroy) }));
            Assert.That(RunFrameSampleTypes(), Is.Empty);
        }

        [Test]
        public void RuntimeMaterialDestroyedWithoutHook_IsRecordedDestroyed()
        {
            // Created at runtime before the recording, which records it from its start.
            var material = new Material(Shader.Find("Hidden/InternalErrorShader"));
            StartRecording(new MaterialRecorderModule(), animated: false);
            Assert.That(RunFrameSampleTypes(), Does.Contain(nameof(PLUME.Sample.Unity.MaterialCreate)));

            Object.DestroyImmediate(material);
            Assert.That(RunFrameSampleTypes(), Is.EqualTo(new[] { nameof(PLUME.Sample.Unity.MaterialDestroy) }));
            Assert.That(RunFrameSampleTypes(), Is.Empty);
        }

#if CORE_RP_ENABLED
        [Test]
        public void RuntimeVolumeProfileDestroyedWithoutHook_IsRecordedDestroyed()
        {
            var volume = Record<UnityEngine.Rendering.Volume>(new VolumeProfileRecorderModule());
            var profile = ScriptableObject.CreateInstance<UnityEngine.Rendering.VolumeProfile>();
            volume.sharedProfile = profile;
            Assert.That(RunFrameSampleTypes(), Does.Contain(nameof(PLUME.Sample.Unity.URP.VolumeProfileCreate)));

            Object.DestroyImmediate(profile);
            Assert.That(RunFrameSampleTypes(),
                Is.EqualTo(new[] { nameof(PLUME.Sample.Unity.URP.VolumeProfileDestroy) }));
            Assert.That(RunFrameSampleTypes(), Is.Empty);
        }
#endif

        [Test]
        public void AnimatorParametersTriggersAndEvents_AreRecorded()
        {
            var animator = Record<Animator>(new AnimatorRecorderModule());
            animator.runtimeAnimatorController = CreateController();
            animator.gameObject.AddComponent<AnimationEventReceiver>();
            animator.Rebind();

            Assert.That(RunFrame(), Is.GreaterThan(0), "Initial state should be recorded.");
            Assert.That(RunFrame(), Is.Zero);

            animator.SetFloat("speed", 2);
            Assert.That(RunFrame(), Is.GreaterThan(0), "Parameter change should be recorded.");

            // The clip lasts 1s, loops, and has an event at 0.5s.
            animator.Update(0.25f);
            Assert.That(RunFrame(), Is.Zero);
            animator.Update(0.5f);
            var eventSize = RunFrame();
            Assert.That(eventSize, Is.GreaterThan(0), "Reached event should be recorded.");
            animator.Update(0.5f);
            Assert.That(RunFrame(), Is.Zero);
            animator.Update(2);
            Assert.That(RunFrame(), Is.EqualTo(2 * eventSize), "Each loop should reach the event.");

            // Consumed by the update before the poll: only recorded by its hook.
            Fixture.SetAnimatorTrigger(animator, "jump");
            animator.Update(0.01f);
            Assert.That(RunFrame(), Is.GreaterThan(0), "Trigger should be recorded.");
        }

        // A controller without layer is reported invalid.
        private static AnimatorController CreateEmptyController()
        {
            var controller = new AnimatorController();
            controller.AddLayer("Base");
            return controller;
        }

        private static AnimatorController CreateController()
        {
            var clip = new AnimationClip();
            clip.SetCurve("", typeof(Transform), "localPosition.x", AnimationCurve.Linear(0, 0, 1, 1));
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = true;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            AnimationUtility.SetAnimationEvents(clip,
                new[] { new AnimationEvent { time = 0.5f, functionName = "Step" } });

            var controller = new AnimatorController();
            controller.AddLayer("Base");
            controller.AddParameter("speed", AnimatorControllerParameterType.Float);
            controller.AddParameter("jump", AnimatorControllerParameterType.Trigger);
            var stateMachine = controller.layers[0].stateMachine;
            var idle = stateMachine.AddState("Idle");
            idle.motion = clip;
            var jump = stateMachine.AddState("Jump");
            idle.AddTransition(jump).AddCondition(AnimatorConditionMode.If, 0, "jump");
            return controller;
        }

        // A component failing to be polled stops being recorded alone: the module and the other components go on.
        [Test]
        public void Poll_OfAFailingComponent_OnlyStopsRecordingIt()
        {
            var module = new FailingLightRecorderModule();
            StartRecording(module, false);
            Light AddLight(string name)
            {
                var go = new GameObject(name);
                go.transform.SetParent(_go.transform);
                var light = go.AddComponent<Light>();
                ((IObjectRecorderModule)module).StartRecordingObject(
                    _ctx.SafeRefProvider.GetOrCreateComponentSafeRef(light), true, _ctx);
                return light;
            }

            var failing = AddLight("failing");
            var healthy = AddLight("healthy");
            RunFrame();

            module.Failing = failing;
            using (var logs = new LogCapture())
            {
                RunFrame();
                Assert.That(logs.Messages, Has.Some.Contains("FailingLightRecorderModule failed during PollComponent"));
            }
            healthy.intensity = 2;

            Assert.That(RunFrame(), Is.GreaterThan(0), "The other component should still be recorded.");
            Assert.IsFalse(module.IsRecordingObject(_ctx.SafeRefProvider.GetOrCreateComponentSafeRef(failing)));
            Assert.IsFalse(_ctx.Faults.IsDisabled(module));
        }

        private class FailingLightRecorderModule : PolledComponentRecorderModule<Light, float, Empty, Empty, Empty, Empty>
        {
            public Light Failing;

            protected override Empty CreateCreateSample(PLUME.Sample.Unity.ComponentIdentifier id) => new();
            protected override Empty CreateDestroySample(PLUME.Sample.Unity.ComponentIdentifier id) => new();
            protected override Empty CreateUpdateSample(PLUME.Sample.Unity.ComponentIdentifier id) => new();

            protected override float ReadState(Light light) =>
                light == Failing ? throw new System.InvalidOperationException("Failing component") : light.intensity;

            protected override void WriteChanges(bool full, ref float recorded, in float current,
                UpdateSampleBuilder sample)
            {
                if (StateDiff.Take(full, ref recorded, current))
                    sample.Get();
            }
        }

        private T Record<T>(IRecorderModule module, bool animated = false) where T : Component
        {
            StartRecording(module, animated);
            var component = _go.AddComponent<T>();
            var safeRef = _ctx.SafeRefProvider.GetOrCreateComponentSafeRef(component);
            ((IObjectRecorderModule)module).StartRecordingObject(safeRef, true, _ctx);
            return component;
        }

        private void StartRecording(IRecorderModule module, bool animated)
        {
            _module = module;
            _ctx = new RecorderContext(new List<IRecorderModule> { module }.AsReadOnly(), new SafeRefProvider(),
                new FileSettingsProvider());
            module.Create(_ctx);
            module.StartRecording(_ctx);
            _ctx.Status = RecorderStatus.Recording;
            _out = new NativeList<byte>(Allocator.Persistent);
            _frame = 0;

            _go = new GameObject("recorded", typeof(RectTransform));
            if (animated)
                _go.AddComponent<Animator>().runtimeAnimatorController = CreateEmptyController();
        }

        private void StopRecording(Component component) =>
            ((IObjectRecorderModule)_module).StopRecordingObject(
                _ctx.SafeRefProvider.GetOrCreateComponentSafeRef(component), true, _ctx);

        private string[] RunFrameSampleTypes()
        {
            var start = _out.Length;
            RunFrame();
            var data = _out.AsArray().GetSubArray(start, _out.Length - start).ToArray();
            return PLUME.Sample.Unity.Frame.Parser.ParseFrom(data).Data
                .Select(sample => sample.TypeUrl[(sample.TypeUrl.LastIndexOf('.') + 1)..]).ToArray();
        }

        private int RunFrame()
        {
            var frameInfo = new FrameInfo((ulong)_frame, _frame++);
            var module = (IFrameDataRecorderModule)_module;
            module.BeforeEnqueueFrameData(frameInfo, _ctx);
            module.EnqueueFrameData(frameInfo, _ctx);
            module.AfterEnqueueFrameData(frameInfo, _ctx);

            var before = _out.Length;
            module.SerializeFrameDataTo(frameInfo, _out);
            return _out.Length - before;
        }
    }
}
