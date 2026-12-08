using System.Collections.Generic;
using System.Linq;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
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
using PLUME.Sample.Unity;
using Unity.Collections;
using UnityEngine;
using UnityEngine.UI;
using Transform = UnityEngine.Transform;

namespace Tests.Editor
{
    /// <summary>
    /// The module reads each transform's pose through its slot in a TransformAccessArray, which moves as other
    /// transforms stop being recorded: every pose must still be recorded for its own transform.
    /// </summary>
    [TestFixture]
    public class TransformRecorderModuleTests
    {
        private readonly List<GameObject> _created = new();

        private TransformRecorderModule _module;
        private RecorderContext _ctx;
        private NativeList<byte> _out;
        private int _frame;
        private float _lastX;

        [SetUp]
        public void SetUp()
        {
            _module = new TransformRecorderModule();
            var modules = new List<IRecorderModule> { _module }.AsReadOnly();
            _ctx = new RecorderContext(modules, new SafeRefProvider(), new FileSettingsProvider());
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

        // Removing a transform moves the last one into its slot.
        [Test]
        public void Pose_AfterStoppingOneInTheMiddleAndRecordingItAgain_IsRecordedForEachTransform()
        {
            var transforms = StartTransforms(3);
            RunFrame();

            ((IObjectRecorderModule)_module).StopRecordingObject(transforms[1], false, _ctx);
            RunFrame();
            Start(transforms[1]);

            CollectionAssert.AreEquivalent(Move(transforms), Positions(RunFrameSamples()));
        }

        // Stopped and recorded again in the same frame, a transform keeps its slot.
        [TestCase(false)]
        [TestCase(true)]
        public void Pose_AfterStoppingAndRecordingAgainInOneFrame_IsRecorded(bool markDestroyedAndCreated)
        {
            var transforms = StartTransforms(3);
            RunFrame();

            var module = (IObjectRecorderModule)_module;
            module.StopRecordingObject(transforms[1], markDestroyedAndCreated, _ctx);
            Assert.IsTrue(module.StartRecordingObject(transforms[1], markDestroyedAndCreated, _ctx));
            var expected = Move(transforms[1], transforms[2]);
            var samples = RunFrameSamples();

            CollectionAssert.AreEquivalent(expected, Positions(samples));
            CollectionAssert.AreEqual(markDestroyedAndCreated ? new[] { IdOf(transforms[1].Component) } : new uint[0],
                Unpack<TransformCreate>(samples).Select(create => create.Component.Id));
            CollectionAssert.IsEmpty(Unpack<TransformDestroy>(samples));
            CollectionAssert.AreEquivalent(Move(transforms[1], transforms[2]), Positions(RunFrameSamples()));
        }

        // The replaced Transform leaves its slot before Unity replaces it, the RectTransform taking a new one.
        [Test]
        public void Pose_AroundAReplacementByARectTransform_IsRecordedForEachTransform()
        {
            var transforms = StartTransforms(3);
            RunFrame();

            var go = transforms[1].Component.gameObject;
            GameObjectHooks.AddComponentAndNotify<Image>(go);
            var rectTransform = _ctx.SafeRefProvider.GetOrCreateComponentSafeRef(go.transform);

            CollectionAssert.AreEquivalent(Move(transforms[0], rectTransform, transforms[2]),
                Positions(RunFrameSamples()));
            CollectionAssert.AreEquivalent(Move(transforms[0], rectTransform, transforms[2]),
                Positions(RunFrameSamples()));
        }

        // A destroyed transform keeps its slot, read by the job, until the frame is collected.
        [TestCase(false)]
        [TestCase(true)]
        public void Pose_AroundADestroyedTransform_IsRecordedForEachTransform(bool hooked)
        {
            var transforms = StartTransforms(3);
            RunFrame();

            var destroyed = transforms[1].Component.gameObject;
            var destroyedId = IdOf(transforms[1].Component);
            _created.Remove(destroyed);
            if (hooked)
            {
                ObjectHooks.DestroyImmediateAndNotify(destroyed);
            }
            else
            {
                // The hook handlers ignore what happens while not recording, as for code the hooks do not see.
                _ctx.Status = RecorderStatus.Stopped;
                Object.DestroyImmediate(destroyed);
                _ctx.Status = RecorderStatus.Recording;
            }

            var expected = Move(transforms[0], transforms[2]);
            var samples = RunFrameSamples();

            CollectionAssert.AreEquivalent(expected, Positions(samples));
            CollectionAssert.AreEqual(new[] { destroyedId },
                Unpack<TransformDestroy>(samples).Select(destroy => destroy.Component.Id));
            CollectionAssert.AreEquivalent(Move(transforms[0], transforms[2]), Positions(RunFrameSamples()));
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

        private Dictionary<uint, int> RunFrameSiblingIndices(bool keyframe = false) =>
            Unpack<TransformUpdate>(RunFrameSamples(keyframe))
                .Where(update => update.HasSiblingIdx)
                .ToDictionary(update => update.Component.Id, update => update.SiblingIdx);

        private List<Any> RunFrameSamples(bool keyframe = false)
        {
            var start = _out.Length;
            RunFrame(keyframe);
            var data = _out.AsArray().GetSubArray(start, _out.Length - start).ToArray();
            return Frame.Parser.ParseFrom(data).Data.ToList();
        }

        private static IEnumerable<T> Unpack<T>(IEnumerable<Any> samples) where T : IMessage, new() =>
            samples.Where(sample => sample.Is(new T().Descriptor)).Select(sample => sample.Unpack<T>());

        // The x of the recorded local positions, by transform id.
        private static Dictionary<uint, float> Positions(IEnumerable<Any> samples) =>
            Unpack<TransformUpdate>(samples)
                .Where(update => update.LocalPosition != null)
                .ToDictionary(update => update.Component.Id, update => update.LocalPosition.X);

        // Moves each transform to an x no transform had: the expected positions, by transform id.
        private Dictionary<uint, float> Move(params IComponentSafeRef<Transform>[] transforms)
        {
            var positions = new Dictionary<uint, float>();
            foreach (var t in transforms)
            {
                t.Component.localPosition = new Vector3(++_lastX, 0, 0);
                positions[IdOf(t.Component)] = _lastX;
            }

            return positions;
        }

        private IComponentSafeRef<Transform>[] StartTransforms(int count)
        {
            var transforms = new IComponentSafeRef<Transform>[count];
            for (var i = 0; i < count; i++)
            {
                var go = new GameObject("t" + i);
                _created.Add(go);
                transforms[i] = _ctx.SafeRefProvider.GetOrCreateComponentSafeRef(go.transform);
                Start(transforms[i]);
            }

            return transforms;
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
