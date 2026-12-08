using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using PLUME.Base.Module.Unity.Renderer.LineRenderer;
using PLUME.Base.Module.Unity.Transform;
using PLUME.Base.Module.Unity.UI.CanvasRenderer;
using PLUME.Base.Module.Unity.UI.RectTransform;
#if CORE_RP_ENABLED
using PLUME.Base.Module.Unity.Volume;
using UnityEngine.Rendering;
#endif
using PLUME.Core.Object.SafeRef;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Core.Settings;
using Unity.Collections;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Tests.Editor
{
    /// <summary>
    /// The lifecycle of the objects of an object recorder module, whatever the way it samples them: nothing is recorded
    /// of an object after its destruction, nor of an object created and destroyed in the same frame.
    /// </summary>
    [TestFixtureSource(nameof(Cases))]
    public class ObjectLifecycleTests
    {
        public sealed class LifecycleCase
        {
            private readonly string _name;
            public readonly Func<IRecorderModule> CreateModule;

            // Creates a recorded object, adding the objects to destroy after the test to the list.
            public readonly Func<List<Object>, Component> CreateObject;

            // Changes what the module records of the object.
            public readonly Action<Component> Change;

            public LifecycleCase(string name, Func<IRecorderModule> createModule,
                Func<List<Object>, Component> createObject, Action<Component> change)
            {
                _name = name;
                CreateModule = createModule;
                CreateObject = createObject;
                Change = change;
            }

            public override string ToString() => _name;
        }

        private static IEnumerable<LifecycleCase> Cases()
        {
            yield return new LifecycleCase("Polled", () => new CanvasRendererRecorderModule(),
                created => NewGameObject(created).AddComponent<CanvasRenderer>(),
                component =>
                {
                    var canvasRenderer = (CanvasRenderer)component;
                    var color = canvasRenderer.GetColor();
                    canvasRenderer.SetColor(new Color(1 - color.r, color.g, color.b, color.a));
                });
            yield return new LifecycleCase("Transform", () => new TransformRecorderModule(),
                created => NewGameObject(created).transform,
                component => ((Transform)component).localPosition += Vector3.one);
            yield return new LifecycleCase("RectTransform", () => new RectTransformRecorderModule(),
                created => NewGameObject(created, typeof(RectTransform)).transform,
                component => ((RectTransform)component).sizeDelta += Vector2.one);
            yield return new LifecycleCase("Positions", () => new LineRendererPositionsRecorderModule(),
                created => NewGameObject(created).AddComponent<LineRenderer>(),
                component =>
                {
                    var lineRenderer = (LineRenderer)component;
                    lineRenderer.SetPosition(0, lineRenderer.GetPosition(0) + Vector3.one);
                });
#if CORE_RP_ENABLED
            yield return new LifecycleCase("VolumeProfile", () => new VolumeProfileRecorderModule(),
                created =>
                {
                    var profile = ScriptableObject.CreateInstance<VolumeProfile>();
                    created.Add(profile.Add<VolumeComponent>());
                    created.Add(profile);
                    var volume = NewGameObject(created).AddComponent<Volume>();
                    volume.sharedProfile = profile;
                    return volume;
                },
                component =>
                {
                    var volumeComponent = ((Volume)component).sharedProfile.components[0];
                    volumeComponent.active = !volumeComponent.active;
                });
#endif
        }

        private static GameObject NewGameObject(List<Object> created, params Type[] components)
        {
            var go = new GameObject("recorded", components);
            created.Add(go);
            return go;
        }

        private readonly LifecycleCase _case;
        private readonly List<Object> _created = new();
        private IRecorderModule _module;
        private RecorderContext _ctx;
        private Component _recorded;
        private int _frame;

        public ObjectLifecycleTests(LifecycleCase lifecycleCase)
        {
            _case = lifecycleCase;
        }

        [SetUp]
        public void SetUp()
        {
            _module = _case.CreateModule();
            _ctx = new RecorderContext(new List<IRecorderModule> { _module }.AsReadOnly(), new SafeRefProvider(),
                new FileSettingsProvider());
            _module.Create(_ctx);
            _module.StartRecording(_ctx);
            _ctx.Status = RecorderStatus.Recording;
            _frame = 0;
            _recorded = _case.CreateObject(_created);
        }

        [TearDown]
        public void TearDown()
        {
            _module.StopRecording(_ctx);
            _ctx.Status = RecorderStatus.Stopped;
            _module.Destroy(_ctx);
            foreach (var obj in _created)
                Object.DestroyImmediate(obj);
            _created.Clear();
        }

        [Test]
        public void ChangedThenDestroyed_RecordsNothingAfterItsDestruction()
        {
            StartRecordingObject();
            RunFrameSampleTypes();

            _case.Change(_recorded);
            StopRecordingObject();

            Assert.That(RunFrameSampleTypes(), Has.All.EndsWith("Destroy"));
        }

        [Test]
        public void CreatedAndDestroyedInTheSameFrame_IsNotRecorded()
        {
            StartRecordingObject();
            StopRecordingObject();

            Assert.That(RunFrameSampleTypes(), Is.Empty);
        }

        // Destroyed then created again, it stays recorded.
        [Test]
        public void RestartedInTheSameFrame_KeepsBeingRecorded()
        {
            StartRecordingObject();
            RunFrameSampleTypes();

            StopRecordingObject();
            StartRecordingObject();
            _case.Change(_recorded);
            Assert.That(RunFrameSampleTypes(), Has.Some.EndsWith("Update"));

            _case.Change(_recorded);
            Assert.That(RunFrameSampleTypes(), Has.Some.EndsWith("Update"));
        }

        private IObjectSafeRef SafeRef => _ctx.SafeRefProvider.GetOrCreateComponentSafeRef(_recorded);

        private void StartRecordingObject() =>
            Assert.IsTrue(((IObjectRecorderModule)_module).StartRecordingObject(SafeRef, true, _ctx));

        private void StopRecordingObject() =>
            Assert.IsTrue(((IObjectRecorderModule)_module).StopRecordingObject(SafeRef, true, _ctx));

        private string[] RunFrameSampleTypes()
        {
            var frameInfo = new FrameInfo((ulong)_frame, _frame++);
            var module = (IFrameDataRecorderModule)_module;
            module.BeforeEnqueueFrameData(frameInfo, _ctx);
            _ctx.StopRecordingDestroyedObjectsIfRequested();
            module.EnqueueFrameData(frameInfo, _ctx);
            module.AfterEnqueueFrameData(frameInfo, _ctx);

            using var output = new NativeList<byte>(Allocator.Persistent);
            module.SerializeFrameDataTo(frameInfo, output);
            return PLUME.Sample.Unity.Frame.Parser.ParseFrom(output.AsArray().ToArray()).Data
                .Select(sample => sample.TypeUrl[(sample.TypeUrl.LastIndexOf('.') + 1)..]).ToArray();
        }
    }
}
