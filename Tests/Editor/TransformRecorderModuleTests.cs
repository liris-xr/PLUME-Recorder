using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using PLUME.Base.Hooks;
using PLUME.Base.Module.Unity.Transform;
using PLUME.Core;
using PLUME.Core.Object.SafeRef;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Core.Settings;
using PLUME.Core.Utils;
using Unity.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace Tests.Editor
{
    /// <summary>
    /// The module keeps transforms, their states and an identifier-to-index map aligned: stopping and recording the
    /// same transform again must keep them so.
    /// </summary>
    [TestFixture]
    public class TransformRecorderModuleTests
    {
        private readonly List<GameObject> _created = new();

        private TransformRecorderModule _module;
        private RecorderContext _ctx;
        private NativeList<byte> _out;
        private int _frame;

        [SetUp]
        public void SetUp()
        {
            _module = new TransformRecorderModule();
            var modules = new List<IRecorderModule> { _module }.AsReadOnly();
            _ctx = new RecorderContext(modules, new SafeRefProvider(), new InMemorySettingsProvider());
            ((IRecorderModule)_module).Create(_ctx);
            ((IRecorderModule)_module).StartRecording(_ctx);
            _ctx.Status = RecorderStatus.Recording;
            _out = new NativeList<byte>(Allocator.Persistent);
            _frame = 0;
        }

        [TearDown]
        public void TearDown()
        {
            ((IRecorderModule)_module).StopRecording(_ctx);
            _ctx.Status = RecorderStatus.Stopped;
            ((IRecorderModule)_module).Destroy(_ctx);
            _out.Dispose();
            foreach (var go in _created)
                Object.DestroyImmediate(go);
            _created.Clear();
        }

        [TestCase(0)]
        [TestCase(2)]
        public void Transform_RecordedAgainAfterStopping_IsRecorded(int stoppedIndex)
        {
            var transforms = new IComponentSafeRef<Transform>[3];
            for (var i = 0; i < transforms.Length; i++)
            {
                var go = new GameObject("t" + i);
                _created.Add(go);
                transforms[i] = _ctx.SafeRefProvider.GetOrCreateComponentSafeRef(go.transform);
                Start(transforms[i]);
            }
            RunFrame();

            var stopped = transforms[stoppedIndex];
            ((IObjectRecorderModule)_module).StopRecordingObject(stopped, false, _ctx);
            RunFrame();
            Start(stopped);
            stopped.Component.localPosition = Vector3.one;
            RunFrame();

            foreach (var t in transforms)
                Assert.IsTrue(_module.IsRecordingObject(t));
        }

        [Test]
        public void Transform_SharesItsGuidWithItsGameObjectIdentifier()
        {
            var go = new GameObject("runtime");
            _created.Add(go);

            var transformGuid = _ctx.SafeRefProvider.GetOrCreateComponentSafeRef(go.transform).Identifier.Guid;

            Assert.AreEqual(_ctx.SafeRefProvider.GetOrCreateGameObjectSafeRef(go).Identifier.TransformGuid,
                transformGuid);
        }

        // Unity replaces the Transform by a RectTransform when a UI component is added. A replaced Transform left in a
        // TransformAccessArray crashes Unity when its GameObject is destroyed (here, in TearDown).
        [Test]
        public void Transform_ReplacedByRectTransform_IsRecordedAsTheSameTransform()
        {
            var go = new GameObject("replaced");
            _created.Add(go);
            var transform = _ctx.SafeRefProvider.GetOrCreateComponentSafeRef(go.transform);
            Start(transform);
            RunFrame();

            var warnings = CountWarnings(() =>
            {
                GameObjectHooks.AddComponentAndNotify<Image>(go);
                RunFrame();
            });

            var rectTransform = _ctx.SafeRefProvider.GetOrCreateComponentSafeRef(go.transform);
            Assert.IsInstanceOf<RectTransform>(rectTransform.Component);
            Assert.IsTrue(_module.IsRecordingObject(rectTransform));
            Assert.IsFalse(_module.IsRecordingObject(transform));
            Assert.AreEqual(transform.Identifier.Guid, rectTransform.Identifier.Guid);
            Assert.AreEqual(0, warnings, "A replacement seen by the hooks must not be reported.");
        }

        [Test]
        public void Transform_DestroyedWithItsGameObject_IsNotReportedAsReplaced()
        {
            var go = new GameObject("destroyed");
            Start(_ctx.SafeRefProvider.GetOrCreateComponentSafeRef(go.transform));
            RunFrame();

            var warnings = CountWarnings(() =>
            {
                Object.DestroyImmediate(go);
                RunFrame();
            });

            Assert.AreEqual(0, warnings);
        }

        [Test]
        public void Transform_DestroyedWithoutHooks_StopsBeingRecorded()
        {
            var go = new GameObject("destroyed unhooked");
            var transform = _ctx.SafeRefProvider.GetOrCreateComponentSafeRef(go.transform);
            Start(transform);
            RunFrame();

            // The hook handlers ignore what happens while not recording, as for code the hooks do not see.
            _ctx.Status = RecorderStatus.Stopped;
            Object.DestroyImmediate(go);
            _ctx.Status = RecorderStatus.Recording;

            RunFrame();

            Assert.IsFalse(_module.IsRecordingObject(transform));
        }

        // An index is a position among the recorded siblings that stay alive, the ones the replay has. Only the moved
        // transforms record theirs: the others shift in the replay as they do here.
        [Test]
        public void SiblingIndex_AfterReordering_IsThePositionAmongRecordedSiblings()
        {
            var parent = new GameObject("parent").transform;
            _created.Add(parent.gameObject);
            Transform NewChild(string name, bool recorded)
            {
                var child = new GameObject(name).transform;
                child.SetParent(parent);
                if (recorded)
                    Start(_ctx.SafeRefProvider.GetOrCreateComponentSafeRef(child));
                return child;
            }

            var a = NewChild("a", true);
            NewChild("unrecorded", false);
            var b = NewChild("b", true);
            var c = NewChild("c", true);
            RunFrame();

            TransformHooks.SetAsFirstSiblingAndNotify(c);
            var d = NewChild("d", true);
            TransformHooks.SetSiblingIndexAndNotify(d, 1);
            ObjectHooks.DestroyImmediateAndNotify(a.gameObject);

            var expected = new Dictionary<uint, int> { [IdOf(c)] = 0, [IdOf(d)] = 1 };
            CollectionAssert.AreEquivalent(expected, RunFrameSiblingIndices());
        }

        // Adding a UI component replaces the parent's Transform by a RectTransform: its children are still read.
        [Test]
        public void SiblingIndex_UnderAParentGettingARectTransform_IsThePositionAmongRecordedSiblings()
        {
            var parent = new GameObject("parent");
            _created.Add(parent);
            Start(_ctx.SafeRefProvider.GetOrCreateComponentSafeRef(parent.transform));
            var label = new GameObject("label").transform;
            var icon = new GameObject("icon").transform;
            _created.Add(label.gameObject);
            _created.Add(icon.gameObject);
            Start(_ctx.SafeRefProvider.GetOrCreateComponentSafeRef(label));
            Start(_ctx.SafeRefProvider.GetOrCreateComponentSafeRef(icon));
            RunFrame();

            TransformHooks.SetParentAndNotify(label, parent.transform);
            TransformHooks.SetParentAndNotify(icon, parent.transform);
            GameObjectHooks.AddComponentAndNotify<Image>(parent);

            var siblingIndices = RunFrameSiblingIndices();
            Assert.AreEqual(0, siblingIndices[IdOf(label)]);
            Assert.AreEqual(1, siblingIndices[IdOf(icon)]);
        }

        // The siblings a move shifted record their index at the next keyframe, which holds every index.
        [Test]
        public void SiblingIndex_OnAKeyframe_IsRecordedForEverySibling()
        {
            var parent = new GameObject("parent").transform;
            _created.Add(parent.gameObject);
            var children = new Transform[3];
            for (var i = 0; i < children.Length; i++)
            {
                children[i] = new GameObject("child" + i).transform;
                children[i].SetParent(parent);
                Start(_ctx.SafeRefProvider.GetOrCreateComponentSafeRef(children[i]));
            }
            RunFrame();

            TransformHooks.SetAsFirstSiblingAndNotify(children[2]);
            RunFrame();

            var expected = new Dictionary<uint, int>
                { [IdOf(children[2])] = 0, [IdOf(children[0])] = 1, [IdOf(children[1])] = 2 };
            CollectionAssert.AreEquivalent(expected, RunFrameSiblingIndices(keyframe: true));
        }

        // A transform no longer recorded without being destroyed stays in the replay, among the siblings counted.
        [Test]
        public void SiblingIndex_CountsTransformsStoppedWithoutBeingDestroyed()
        {
            var parent = new GameObject("parent").transform;
            _created.Add(parent.gameObject);
            var children = new IComponentSafeRef<Transform>[3];
            for (var i = 0; i < children.Length; i++)
            {
                var child = new GameObject("child" + i).transform;
                child.SetParent(parent);
                children[i] = _ctx.SafeRefProvider.GetOrCreateComponentSafeRef(child);
                Start(children[i]);
            }
            RunFrame();

            ((IObjectRecorderModule)_module).StopRecordingObject(children[0], false, _ctx);
            RunFrame();
            TransformHooks.SetAsFirstSiblingAndNotify(children[1].Component);
            RunFrame();

            var expected = new Dictionary<uint, int>
                { [IdOf(children[1].Component)] = 0, [IdOf(children[2].Component)] = 2 };
            CollectionAssert.AreEquivalent(expected, RunFrameSiblingIndices(keyframe: true));
        }

        private uint IdOf(Transform t) =>
            SampleUtils.GetComponentIdentifierPayload(_ctx.SafeRefProvider.GetOrCreateComponentSafeRef(t)).Id;

        private Dictionary<uint, int> RunFrameSiblingIndices(bool keyframe = false)
        {
            var start = _out.Length;
            RunFrame(keyframe);
            var data = _out.AsArray().GetSubArray(start, _out.Length - start).ToArray();
            return PLUME.Sample.Unity.Frame.Parser.ParseFrom(data).Data
                .Where(sample => sample.Is(PLUME.Sample.Unity.TransformUpdate.Descriptor))
                .Select(sample => sample.Unpack<PLUME.Sample.Unity.TransformUpdate>())
                .Where(update => update.HasSiblingIdx)
                .ToDictionary(update => update.Component.Id, update => update.SiblingIdx);
        }

        private static int CountWarnings(System.Action action)
        {
            var warnings = 0;
            void OnLog(string message, string stackTrace, LogType type)
            {
                if (type == LogType.Warning)
                    warnings++;
            }

            Application.logMessageReceived += OnLog;
            try
            {
                action();
            }
            finally
            {
                Application.logMessageReceived -= OnLog;
            }

            return warnings;
        }

        private void Start(IComponentSafeRef<Transform> t)
        {
            Assert.IsTrue(((IObjectRecorderModule)_module).StartRecordingObject(t, false, _ctx));
        }

        private void RunFrame(bool keyframe = false)
        {
            var frameInfo = new FrameInfo((ulong)_frame, _frame++, keyframe);
            var module = (IFrameDataRecorderModule)_module;
            module.BeforeEnqueueFrameData(frameInfo, _ctx);
            _ctx.StopRecordingDestroyedObjectsIfRequested();
            module.EnqueueFrameData(frameInfo, _ctx);
            module.AfterEnqueueFrameData(frameInfo, _ctx);
            module.SerializeFrameDataTo(frameInfo, _out);
        }
    }
}
