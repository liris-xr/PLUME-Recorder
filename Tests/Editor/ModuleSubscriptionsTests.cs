using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using PLUME.Base.Hooks;
using PLUME.Core;
using PLUME.Core.Object.SafeRef;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Core.Settings;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Tests.Editor
{
    [TestFixture]
    public class ModuleSubscriptionsTests
    {
        // Without domain reload, the recorder creates its modules again at each play, destroying the previous ones.
        [Test]
        public void CreatingAndDestroyingTheModulesTwice_LeavesTheStaticEventsAsTheyWere()
        {
            var before = HandlerCounts();

            for (var play = 0; play < 2; play++)
            {
                var modules = RecorderModuleManager.InstantiateRecorderModulesFromAllAssemblies();
                var ctx = new RecorderContext(Array.AsReadOnly(modules), new SafeRefProvider(),
                    new InMemorySettingsProvider());

                foreach (var module in modules)
                    module.Create(ctx);
                Assert.That(HandlerCounts().Values.Sum(), Is.GreaterThan(before.Values.Sum()));

                foreach (var module in modules)
                    module.Destroy(ctx);
                Assert.That(HandlerCounts(), Is.EqualTo(before));
            }
        }

        // An event stops calling its handlers at the first exception: a failing module must not starve the next ones.
        [Test]
        public void ThrowingHandler_IsReportedOnce_AndEveryModuleKeepsHandlingTheEvent()
        {
            var failing = new ProbeModule { Throws = true };
            var healthy = new ProbeModule();
            var ctx = Create(failing, healthy);
            ctx.Status = RecorderStatus.Recording;
            ErrorReporter.Reset(new RecordingHealth(null));
            try
            {
                using (var logs = new LogCapture())
                {
                    ChangeHooks.NotifyChanged(null);
                    ChangeHooks.NotifyChanged(null);
                    Assert.That(logs.Messages.Count(message => message.Contains("ProbeModule failed to handle an event")),
                        Is.EqualTo(1));
                }

                Assert.IsFalse(ctx.Faults.IsDisabled(failing));
                Assert.That(failing.Calls, Is.EqualTo(2));
                Assert.That(healthy.Calls, Is.EqualTo(2));
            }
            finally
            {
                Destroy(ctx);
            }
        }

        // As an object failing in a per-frame loop: the others keep being recorded.
        [Test]
        public void HandlerFailingOnARecordedObject_StopsRecordingThatObjectOnly()
        {
            var module = new ProbeComponentModule();
            var ctx = Create(module);
            ctx.Status = RecorderStatus.Recording;
            ((IRecorderModule)module).StartRecording(ctx);
            var frames = new FrameStepperHarness(ctx);
            var failing = new GameObject("failing").AddComponent<BoxCollider>();
            var healthy = new GameObject("healthy").AddComponent<BoxCollider>();
            ErrorReporter.Reset(new RecordingHealth(null));
            try
            {
                var failingRef = ctx.SafeRefProvider.GetOrCreateComponentSafeRef(failing);
                var healthyRef = ctx.SafeRefProvider.GetOrCreateComponentSafeRef(healthy);
                ((IObjectRecorderModule)module).StartRecordingObject(failingRef, true, ctx);
                ((IObjectRecorderModule)module).StartRecordingObject(healthyRef, true, ctx);
                module.Failing = failing;

                using (var logs = new LogCapture())
                {
                    ChangeHooks.NotifyChanged(failing);
                    ChangeHooks.NotifyChanged(healthy);
                    Assert.That(logs.Messages, Has.Some.Contains("ProbeComponentModule failed during EventHandler"));
                }

                Assert.IsFalse(ctx.Faults.IsDisabled(module));
                Assert.IsFalse(module.IsRecordingObject(failingRef));
                Assert.IsTrue(module.IsRecordingObject(healthyRef));
                Assert.That(module.Handled, Is.EqualTo(new[] { healthy }));

                // Its stop runs once the frame is collected, as any stop: the module cleans up after it.
                frames.RunFrame();
                Assert.That(module.Stopped, Is.EqualTo(new[] { failing }));
            }
            finally
            {
                ((IRecorderModule)module).StopRecording(ctx);
                Destroy(ctx);
                frames.Dispose();
                Object.DestroyImmediate(failing.gameObject);
                Object.DestroyImmediate(healthy.gameObject);
            }
        }

        [Test]
        public void Handler_DoesNotRunWhileNotRecording()
        {
            var module = new ProbeModule();
            var ctx = Create(module);
            try
            {
                ChangeHooks.NotifyChanged(null);
                Assert.That(module.Calls, Is.Zero);
            }
            finally
            {
                Destroy(ctx);
            }
        }

        [Test]
        public void HandlerSubscribedWhileNotRecording_RunsWhileNotRecording()
        {
            var module = new ProbeModule { WhileNotRecording = true };
            var ctx = Create(module);
            try
            {
                ChangeHooks.NotifyChanged(null);
                Assert.That(module.Calls, Is.EqualTo(1));
            }
            finally
            {
                Destroy(ctx);
            }
        }

        private sealed class ProbeModule : RecorderModule
        {
            public bool Throws;
            public bool WhileNotRecording;
            public int Calls;

            protected override void OnCreate(RecorderContext ctx)
            {
                base.OnCreate(ctx);
                Subscribe<UnityEngine.Object>(
                    h => ChangeHooks.OnChanged += h.Invoke, h => ChangeHooks.OnChanged -= h.Invoke,
                    _ =>
                    {
                        Calls++;
                        if (Throws)
                            throw new InvalidOperationException("Failing handler");
                    }, WhileNotRecording);
            }
        }

        private sealed class ProbeComponentModule : ComponentRecorderModule<BoxCollider, NoFrameData>
        {
            public BoxCollider Failing;
            public readonly List<BoxCollider> Handled = new();
            public readonly List<BoxCollider> Stopped = new();

            protected override void OnCreate(RecorderContext ctx)
            {
                base.OnCreate(ctx);
                Subscribe<UnityEngine.Object>(
                    h => ChangeHooks.OnChanged += h.Invoke, h => ChangeHooks.OnChanged -= h.Invoke,
                    obj =>
                    {
                        if (obj == Failing)
                            throw new InvalidOperationException("Failing object");
                        Handled.Add((BoxCollider)obj);
                    });
            }

            protected override void OnStopRecordingObject(IComponentSafeRef<BoxCollider> objSafeRef,
                RecorderContext ctx) => Stopped.Add(objSafeRef.Component);

            protected override NoFrameData CollectFrameData(FrameInfo frameInfo, RecorderContext ctx) => new();
        }

        private static RecorderContext Create(params IRecorderModule[] modules)
        {
            var ctx = new RecorderContext(Array.AsReadOnly(modules), new SafeRefProvider(), new InMemorySettingsProvider());
            foreach (var module in modules)
                module.Create(ctx);
            return ctx;
        }

        private static void Destroy(RecorderContext ctx)
        {
            ctx.Status = RecorderStatus.Stopped;
            foreach (var module in ctx.Modules)
                module.Destroy(ctx);
        }

        // The context dispatches the hooks to the modules while recording.
        [Test]
        public void StoppingTheRecording_LeavesTheStaticEventsAsTheyWere()
        {
            var before = HandlerCounts();
            var ctx = new RecorderContext(Array.AsReadOnly(Array.Empty<IRecorderModule>()), new SafeRefProvider(),
                new InMemorySettingsProvider());

            ctx.Status = RecorderStatus.Recording;
            Assert.That(HandlerCounts().Values.Sum(), Is.GreaterThan(before.Values.Sum()));

            ctx.Status = RecorderStatus.Stopping;
            Assert.That(HandlerCounts(), Is.EqualTo(before));
        }

        // The number of handlers of every static event of the hooks.
        private static Dictionary<string, int> HandlerCounts()
        {
            var counts = new Dictionary<string, int>();
            foreach (var type in typeof(ObjectHooks).Assembly.GetTypes())
            {
                foreach (var e in type.GetEvents(BindingFlags.Public | BindingFlags.Static))
                {
                    var handlers = type.GetField(e.Name, BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null);
                    counts[$"{type.Name}.{e.Name}"] = (handlers as Delegate)?.GetInvocationList().Length ?? 0;
                }
            }

            return counts;
        }
    }
}
