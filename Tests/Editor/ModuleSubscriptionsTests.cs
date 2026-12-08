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
using PLUME.Core.Settings;
using PLUME.Core.Utils;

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
                    new FileSettingsProvider());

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
        public void ThrowingHandler_DisablesOnlyItsModule_AndTheNextModulesStillHandleTheEvent()
        {
            var failing = new ProbeModule { Throws = true };
            var healthy = new ProbeModule();
            var ctx = Create(failing, healthy);
            ctx.Status = RecorderStatus.Recording;
            ErrorReporter.Reset();
            try
            {
                using (var logs = new LogCapture())
                {
                    ChangeHooks.NotifyChanged(null);
                    Assert.That(logs.Messages, Has.Some.Contains("ProbeModule failed during an event handler"));
                }

                Assert.IsTrue(ctx.Faults.IsDisabled(failing));
                Assert.IsFalse(ctx.Faults.IsDisabled(healthy));
                Assert.That(healthy.Calls, Is.EqualTo(1));

                ChangeHooks.NotifyChanged(null);
                Assert.That(failing.Calls, Is.EqualTo(1), "A disabled module should not handle events.");
                Assert.That(healthy.Calls, Is.EqualTo(2));
            }
            finally
            {
                Destroy(ctx);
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

        private static RecorderContext Create(params IRecorderModule[] modules)
        {
            var ctx = new RecorderContext(Array.AsReadOnly(modules), new SafeRefProvider(), new FileSettingsProvider());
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
                new FileSettingsProvider());

            ctx.Status = RecorderStatus.Recording;
            Assert.That(HandlerCounts().Values.Sum(), Is.GreaterThan(before.Values.Sum()));

            ctx.Status = RecorderStatus.Stopping;
            Assert.That(HandlerCounts(), Is.EqualTo(before));
        }

        // The number of handlers of every static event of the hooks, and of the unbundled asset declarations.
        private static Dictionary<string, int> HandlerCounts()
        {
            var counts = new Dictionary<string, int>();
            foreach (var type in typeof(ObjectHooks).Assembly.GetTypes().Append(typeof(SampleUtils)))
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
