using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using PLUME.Base.Module.Unity.Materials;
using PLUME.Core.Object.SafeRef;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Core.Settings;
using Unity.Collections;
using UnityEngine;
using UnityEngine.TestTools;
using Debug = UnityEngine.Debug;
using Fixture = Tests.HooksFixture.HooksFixture;
using Object = UnityEngine.Object;

namespace Tests.Runtime
{
    /// <summary>
    /// Cost per frame of recording materials animated every frame from hooked code, including the hooks. In play mode,
    /// where renderer.material is the regular use. Explicit: run on demand.
    /// </summary>
    [TestFixture, Explicit("Benchmark")]
    public class MaterialBenchmarkTests
    {
        private const int Frames = 200;

        // The recorder starts on play by default: only the measured module records.
        [UnitySetUp]
        public IEnumerator SetUp()
        {
            if (!PlumeRecorder.IsRecording)
                yield break;

            var stop = PlumeRecorder.StopRecording();
            yield return new WaitUntil(() => stop.IsCompleted);
        }

        [TestCase(500)]
        public void AnimatedMaterialInstances(int count) =>
            Measure(count, (renderers, time) => Fixture.AnimateMaterials(renderers, time));

        [TestCase(500)]
        public void AnimatedPropertyBlocks(int count)
        {
            var block = new MaterialPropertyBlock();
            Measure(count, (renderers, time) => Fixture.AnimatePropertyBlocks(renderers, block, time));
        }

        private static void Measure(int count, Action<Renderer[], float> animate)
        {
            var module = new MaterialRecorderModule();
            var ctx = new RecorderContext(new List<IRecorderModule> { module }.AsReadOnly(), new SafeRefProvider(),
                new InMemorySettingsProvider());
            IRecorderModule recorderModule = module;
            recorderModule.Create(ctx);
            recorderModule.StartRecording(ctx);
            ctx.Status = RecorderStatus.Recording;

            var renderers = new Renderer[count];
            for (var i = 0; i < count; i++)
                renderers[i] = GameObject.CreatePrimitive(PrimitiveType.Cube).GetComponent<Renderer>();

            var output = new NativeList<byte>(Allocator.Persistent);
            IFrameDataRecorderModule frameModule = module;
            using var frameQueue = new BlockingCollection<FrameInfo>();
            var time = 0UL;
            // Without keyframes, which the benchmark leaves out: no record to announce them to.
            var stepper = new FrameStepper(ctx, frameQueue, () => time, 0, 0, 1);
            stepper.StartRecording();

            // As FrameStepperHarness, which this assembly cannot reference.
            void RunFrame(int frame)
            {
                animate(renderers, frame * 0.016f);
                time = (ulong)frame;
                stepper.EarlyUpdate(0);
                stepper.PreUpdate();
                stepper.Update();
                stepper.PreLateUpdate();
                stepper.PostLateUpdate(frame);
                while (frameQueue.TryTake(out var frameInfo))
                {
                    using var writer = new FrameDataWriter(Allocator.Temp);
                    frameModule.SerializeFrameData(frameInfo, writer);
                    writer.CopyTo(output);
                }
            }

            try
            {
                // Creation frame, then animated frames.
                RunFrame(0);
                var outputBefore = output.Length;

                var stopwatch = Stopwatch.StartNew();
                for (var frame = 1; frame <= Frames; frame++)
                    RunFrame(frame);
                stopwatch.Stop();
                var recordedMs = stopwatch.Elapsed.TotalMilliseconds / Frames;

                // The same animation without recording: the application's own cost.
                ctx.Status = RecorderStatus.Stopped;
                stopwatch.Restart();
                for (var frame = 1; frame <= Frames; frame++)
                    animate(renderers, frame * 0.016f);
                stopwatch.Stop();
                var overheadMs = recordedMs - stopwatch.Elapsed.TotalMilliseconds / Frames;

                Debug.Log($"{TestContext.CurrentContext.Test.Name}: {count} renderers, recording overhead " +
                          $"{overheadMs:0.000} ms/frame ({overheadMs * 1e6 / count:0} ns/renderer), " +
                          $"{(output.Length - outputBefore) / Frames} bytes/frame");
            }
            finally
            {
                recorderModule.StopRecording(ctx);
                ctx.Status = RecorderStatus.Stopped;
                recorderModule.Destroy(ctx);
                output.Dispose();

                foreach (var renderer in renderers)
                {
                    if (renderer.sharedMaterial != null && renderer.sharedMaterial.GetInstanceID() < 0)
                        Object.DestroyImmediate(renderer.sharedMaterial);
                    Object.DestroyImmediate(renderer.gameObject);
                }
            }
        }
    }
}
