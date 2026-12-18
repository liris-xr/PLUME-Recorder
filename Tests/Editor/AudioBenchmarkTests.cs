using System;
using System.Collections.Generic;
using System.Diagnostics;
using NUnit.Framework;
using PLUME.Base.Hooks;
using PLUME.Base.Module.Unity.Audio;
using PLUME.Core.Object.SafeRef;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module;
using PLUME.Core.Settings;
using UnityEngine;
using UnityEngine.Profiling;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace Tests.Editor
{
    /// <summary>
    /// Cost per frame of the parametric audio recording (sources, listener, settings) in a scene with many audio
    /// sources, half of them playing: idle, or with a quarter of them changing volume and pitch every frame and one
    /// restarted (stop and play commands). The changes are notified as hooked code notifies them. Explicit: run on
    /// demand.
    /// </summary>
    [TestFixture, Explicit("Benchmark")]
    public class AudioBenchmarkTests
    {
        private const int Frames = 900; // 10 s at 90 Hz
        private const int FramesPerMinute = 90 * 60;

        [TestCase(50, false)]
        [TestCase(50, true)]
        [TestCase(200, false)]
        [TestCase(200, true)]
        public void AudioSources(int count, bool changing)
        {
            var modules = new List<IRecorderModule>
                { new AudioSourceRecorderModule(), new AudioListenerRecorderModule(), new AudioSettingsRecorderModule() };
            var ctx = new RecorderContext(modules.AsReadOnly(), new SafeRefProvider(), new InMemorySettingsProvider());
            var frames = new FrameStepperHarness(ctx);
            foreach (var module in modules)
                module.Create(ctx);
            ctx.Status = RecorderStatus.Recording;
            foreach (var module in modules)
                module.StartRecording(ctx);

            var root = new GameObject("benchmark");
            var clip = AudioClip.Create("clip", 44100, 1, 44100, false);
            var sources = new AudioSource[count];

            try
            {
                StartRecording(modules[1], root.AddComponent<AudioListener>(), ctx);
                for (var i = 0; i < count; i++)
                {
                    var go = new GameObject("source");
                    go.transform.SetParent(root.transform, false);
                    sources[i] = go.AddComponent<AudioSource>();
                    sources[i].clip = clip;
                    sources[i].loop = true;
                    if (i % 2 == 0)
                        sources[i].Play();
                    StartRecording(modules[0], sources[i], ctx);
                }

                int Step(int frame)
                {
                    if (changing)
                    {
                        for (var i = 0; i < count; i += 4)
                        {
                            sources[i].volume = 0.5f + 0.5f * Mathf.Sin(frame * 0.1f + i);
                            sources[i].pitch = 1f + 0.1f * Mathf.Sin(frame * 0.05f + i);
                            ChangeHooks.NotifyChanged(sources[i]);
                        }

                        var restarted = sources[frame % count];
                        AudioSourceHooks.StopAndNotify(restarted);
                        AudioSourceHooks.PlayAndNotify(restarted);
                    }

                    return frames.RunFrame();
                }

                // Creation frames and warm-up.
                for (var f = 0; f < 32; f++)
                    Step(f);
                frames.Record.TakeTimestampedSamples();

                // Unity's Mono does not count GC.GetAllocatedBytesForCurrentThread: the allocations are counted by the
                // profiler, as Is.Not.AllocatingGCMemory() does.
                var stopwatch = new Stopwatch();
                var allocations = Recorder.Get("GC.Alloc");
                allocations.enabled = false;
                allocations.FilterToCurrentThread();
                allocations.enabled = true;
                GC.KeepAlive(new object[4]);
                allocations.enabled = false;
                allocations.CollectFromAllThreads();
                Assume.That(allocations.sampleBlockCount, Is.Positive, "The allocations are not counted.");
                allocations.enabled = true;
                var bytes = 0L;
                stopwatch.Start();
                for (var f = 0; f < Frames; f++)
                    bytes += Step(f);
                stopwatch.Stop();
                allocations.enabled = false;
                allocations.CollectFromAllThreads();
                var allocated = allocations.sampleBlockCount;

                foreach (var sample in frames.Record.TakeTimestampedSamples())
                    bytes += sample.Payload.CalculateSize();

                Debug.Log($"[AudioBenchmark] {count} sources, {(changing ? "changing" : "idle")}: " +
                          $"{stopwatch.Elapsed.TotalMilliseconds / Frames:0.000} ms/frame, " +
                          $"{(double)allocated / Frames:0.00} allocations/frame, " +
                          $"{bytes * FramesPerMinute / Frames / 1024.0:0.0} KiB/min at 90 Hz");

                if (!changing)
                    Assert.That(allocated, Is.Zero, "An idle scene should allocate nothing.");
            }
            finally
            {
                ctx.Status = RecorderStatus.Stopped;
                foreach (var module in modules)
                {
                    module.StopRecording(ctx);
                    module.Destroy(ctx);
                }

                frames.Dispose();
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(clip);
            }
        }

        private static void StartRecording(IRecorderModule module, Component component, RecorderContext ctx) =>
            ((IObjectRecorderModule)module).StartRecordingObject(
                ctx.SafeRefProvider.GetOrCreateComponentSafeRef(component), true, ctx);
    }
}
