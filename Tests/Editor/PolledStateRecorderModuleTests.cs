using System.Collections.Generic;
using NUnit.Framework;
using PLUME.Base.Module.Unity.Camera;
using PLUME.Base.Module.Unity.LODGroups;
using PLUME.Base.Module.Unity.Renderer.SpriteRenderer;
#if PHYSICS_ENABLED
using PLUME.Base.Module.Unity.Colliders;
#endif
#if PARTICLE_SYSTEM_ENABLED
using PLUME.Base.Module.Unity.Particles;
#endif
using PLUME.Base.Module.Unity.UI.Graphics.Text;
using PLUME.Core.Object.SafeRef;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Core.Settings;
using Unity.Collections;
using UnityEngine;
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

        private T Record<T>(IRecorderModule module, bool animated = false) where T : Component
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
                _go.AddComponent<Animator>();
            var component = _go.AddComponent<T>();
            var safeRef = _ctx.SafeRefProvider.GetOrCreateComponentSafeRef(component);
            ((IObjectRecorderModule)module).StartRecordingObject(safeRef, true, _ctx);
            return component;
        }

        private int RunFrame()
        {
            var frameInfo = new FrameInfo((ulong)_frame, _frame++);
            var module = (IFrameDataRecorderModule)_module;
            module.BeforeEnqueueFrameData(frameInfo, _ctx);
            module.EnqueueFrameData(frameInfo, _ctx);
            module.AfterEnqueueFrameData(frameInfo, _ctx);

            var before = _out.Length;
            module.SerializeFrameData(frameInfo, new FrameDataWriter(_out));
            return _out.Length - before;
        }
    }
}
