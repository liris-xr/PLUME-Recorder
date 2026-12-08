using System.Collections.Generic;
using NUnit.Framework;
using PLUME.Base.Hooks;
using PLUME.Base.Module.Unity.UI.RectTransform;
using PLUME.Core.Object.SafeRef;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Core.Settings;
using Unity.Collections;
using UnityEngine;

namespace Tests.Editor
{
    /// <summary>
    /// A RectTransform's layout (anchors, pivot, size, anchored position) must be recorded when it changes, not only
    /// when it is created.
    /// </summary>
    [TestFixture]
    public class RectTransformRecorderModuleTests
    {
        private RectTransformRecorderModule _module;
        private RecorderContext _ctx;
        private NativeList<byte> _out;
        private GameObject _go;
        private RectTransform _rectTransform;
        private int _frame;

        [SetUp]
        public void SetUp()
        {
            _module = new RectTransformRecorderModule();
            var modules = new List<IRecorderModule> { _module }.AsReadOnly();
            _ctx = new RecorderContext(modules, new SafeRefProvider(), new FileSettingsProvider());
            ((IRecorderModule)_module).Create(_ctx);
            ((IRecorderModule)_module).StartRecording(_ctx);
            _ctx.Status = RecorderStatus.Recording;
            _out = new NativeList<byte>(Allocator.Persistent);
            _frame = 0;

            _go = new GameObject("rect", typeof(RectTransform));
            _rectTransform = (RectTransform)_go.transform;
            var safeRef = _ctx.SafeRefProvider.GetOrCreateComponentSafeRef(_rectTransform);
            ((IObjectRecorderModule)_module).StartRecordingObject(safeRef, true, _ctx);
        }

        [TearDown]
        public void TearDown()
        {
            ((IRecorderModule)_module).StopRecording(_ctx);
            _ctx.Status = RecorderStatus.Stopped;
            ((IRecorderModule)_module).Destroy(_ctx);
            _out.Dispose();
            Object.DestroyImmediate(_go);
        }

        [Test]
        public void UnchangedLayout_EmitsNothing()
        {
            Assert.That(RunFrame(), Is.GreaterThan(0), "Creation should be recorded.");
            Assert.That(RunFrame(), Is.Zero);
        }

        [Test]
        public void ChangedLayout_IsRecorded()
        {
            RunFrame();

            _rectTransform.sizeDelta += Vector2.one;
            Assert.That(RunFrame(), Is.GreaterThan(0), "Size change should be recorded.");

            _rectTransform.anchorMin = new Vector2(0.25f, 0.25f);
            Assert.That(RunFrame(), Is.GreaterThan(0), "Anchor change should be recorded.");

            Assert.That(RunFrame(), Is.Zero);
        }

        // This editor assembly is not hooked: its calls are made as Unity's UI package makes them.
        [Test]
        public void ActivationOutsideHooks_IsNotified()
        {
            RunFrame();
            var notified = new List<bool>();
            void OnActiveChanged(GameObject go, bool active)
            {
                if (go == _go)
                    notified.Add(active);
            }

            GameObjectHooks.OnActiveChanged += OnActiveChanged;
            try
            {
                _go.SetActive(false);
                RunFrame();
                RunFrame();
            }
            finally
            {
                GameObjectHooks.OnActiveChanged -= OnActiveChanged;
            }

            CollectionAssert.AreEqual(new[] { false }, notified);
        }

        [Test]
        public void ChildCreatedOutsideHooks_IsNotifiedAsCreated()
        {
            RunFrame();
            var child = new GameObject("child", typeof(RectTransform));
            child.transform.SetParent(_go.transform, false);
            var created = new List<GameObject>();
            void OnCreated(GameObject go) => created.Add(go);

            GameObjectHooks.OnCreated += OnCreated;
            try
            {
                RunFrame();
            }
            finally
            {
                GameObjectHooks.OnCreated -= OnCreated;
            }

            CollectionAssert.Contains(created, child);
        }

        [Test]
        public void ComponentAddedOutsideHooks_IsNotified()
        {
            RunFrame();
            var group = _go.AddComponent<CanvasGroup>();
            var added = new List<Component>();
            void OnComponentAdded(GameObject go, Component component) => added.Add(component);

            GameObjectHooks.OnComponentAdded += OnComponentAdded;
            try
            {
                RunFrame();
            }
            finally
            {
                GameObjectHooks.OnComponentAdded -= OnComponentAdded;
            }

            CollectionAssert.Contains(added, group);
        }

        // Polled after its destruction, its hierarchy change would notify it created again, past its destruction.
        [Test]
        public void ChangedOutsideHooksThenDestroyed_IsNotRecordedAgain()
        {
            RunFrame();
            _go.AddComponent<CanvasGroup>();
            var safeRef = _ctx.SafeRefProvider.GetOrCreateComponentSafeRef(_rectTransform);
            ((IObjectRecorderModule)_module).StopRecordingObject(safeRef, true, _ctx);

            RunFrame();

            Assert.IsFalse(_module.IsRecordingObject(safeRef));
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
