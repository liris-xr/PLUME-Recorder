using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using PLUME.Base.Hooks;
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
