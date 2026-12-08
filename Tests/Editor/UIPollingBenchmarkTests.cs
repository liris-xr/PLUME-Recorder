using System;
using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using PLUME.Base.Module.Unity.UI.Graphics.Text;
using PLUME.Base.Module.Unity.UI.RectTransform;
using PLUME.Core.Object.SafeRef;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Core.Settings;
using Unity.Collections;
using UnityEngine;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace Tests.Editor
{
    /// <summary>
    /// Cost per frame of polling large UIs whose state does not change, the common case. Explicit: run on demand.
    /// </summary>
    [TestFixture, Explicit("Benchmark")]
    public class UIPollingBenchmarkTests
    {
        private const int Frames = 200;

        [TestCase(5000)]
        public void RectTransforms(int count) => Measure(new RectTransformRecorderModule(), typeof(RectTransform), count);

        [TestCase(1000)]
        public void LegacyTexts(int count) => Measure(new TextRecorderModule(), typeof(UnityEngine.UI.Text), count);

        private static void Measure(IRecorderModule module, Type componentType, int count)
        {
            var ctx = new RecorderContext(new List<IRecorderModule> { module }.AsReadOnly(), new SafeRefProvider(),
                new InMemorySettingsProvider());
            module.Create(ctx);
            module.StartRecording(ctx);
            ctx.Status = RecorderStatus.Recording;

            var root = new GameObject("benchmark", typeof(RectTransform));
            var output = new NativeList<byte>(Allocator.Persistent);

            try
            {
                for (var i = 0; i < count; i++)
                {
                    var go = new GameObject("element", typeof(RectTransform));
                    go.transform.SetParent(root.transform, false);
                    var component = componentType == typeof(RectTransform) ? go.transform : go.AddComponent(componentType);
                    ((IObjectRecorderModule)module).StartRecordingObject(
                        ctx.SafeRefProvider.GetOrCreateComponentSafeRef(component), true, ctx);
                }

                var frameModule = (IFrameDataRecorderModule)module;

                void RunFrame(int frame)
                {
                    var frameInfo = new FrameInfo((ulong)frame, frame);
                    frameModule.BeforeEnqueueFrameData(frameInfo, ctx);
                    frameModule.EnqueueFrameData(frameInfo, ctx);
                    frameModule.AfterEnqueueFrameData(frameInfo, ctx);
                    frameModule.SerializeFrameDataTo(frameInfo, output);
                }

                // Creation frames, then unchanged frames.
                RunFrame(0);
                RunFrame(1);

                var stopwatch = Stopwatch.StartNew();
                for (var frame = 2; frame < 2 + Frames; frame++)
                    RunFrame(frame);
                stopwatch.Stop();

                var msPerFrame = stopwatch.Elapsed.TotalMilliseconds / Frames;
                Debug.Log($"{module.GetType().Name}: {count} objects, {msPerFrame:0.000} ms/frame, " +
                          $"{msPerFrame * 1e6 / count:0} ns/object");
            }
            finally
            {
                module.StopRecording(ctx);
                ctx.Status = RecorderStatus.Stopped;
                module.Destroy(ctx);
                output.Dispose();
                Object.DestroyImmediate(root);
            }
        }
    }
}
