using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Google.Protobuf;
using K4os.Compression.LZ4.Streams;
using NUnit.Framework;
using PLUME.Core.Recorder;
using PLUME.Core.Settings;
using PLUME.Sample;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Frame = PLUME.Sample.Unity.Frame;

namespace Tests.Runtime
{
    /// <summary>
    /// Records a session doing what applications commonly do, through the injected hooks as user code, and checks the
    /// record a reader gets: nothing logged as an error, every kind of change recorded, decodable from each keyframe.
    /// </summary>
    public class RecordingScenarioTests
    {
        private const string RecordName = "PlumeScenarioTest";

        private readonly List<string> _errors = new();
        private readonly List<Object> _created = new();

        // The recorder starts on play by default: each scenario makes records of its own.
        [UnitySetUp]
        public IEnumerator SetUp()
        {
            if (PlumeRecorder.IsRecording)
                yield return Wait(PlumeRecorder.StopRecording());
            DeleteRecords();
            Application.logMessageReceived += OnLog;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Application.logMessageReceived -= OnLog;
            if (PlumeRecorder.IsRecording)
                yield return Wait(PlumeRecorder.StopRecording());
            foreach (var obj in _created)
                Object.Destroy(obj);
            DeleteRecords();
        }

        [UnityTest]
        public IEnumerator RecordingASession_GivesADecodableRecordWithoutErrors()
        {
            var settings = new FileSettingsProvider().GetOrCreate<FrameRecorderModuleSettings>();
            var keyframeInterval = settings.KeyframeInterval;
            Assume.That(keyframeInterval, Is.GreaterThan(0), "Keyframes are disabled in the settings.");

            PlumeRecorder.StartRecording(RecordName);

            yield return PlayScenario(keyframeInterval + 1.5f);
            yield return Wait(PlumeRecorder.StopRecording());

            Assert.That(_errors, Is.Empty, "Errors were logged while recording.");

            var path = Directory.GetFiles(Application.persistentDataPath, RecordName + "_*.plm").Single();
            var types = ReadSamples(path, 0).SelectMany(SampleTypes).ToHashSet();

            Assert.That(types, Does.Not.Contain("Empty"), "Placeholder samples were recorded.");
            Assert.That(types, Is.SupersetOf(new[]
            {
                "GameObjectCreate", "GameObjectDestroy", "TransformUpdate", "LightUpdate", "MaterialCreate",
                "MeshCreate", "MeshUpdate", "ParticleSystemEvent", "TextUpdate", "ImageUpdate", "ButtonClick",
                "LoadScene", "UnloadScene"
            }));

            var keyframes = ReadMetrics(path).Keyframes;
            Assert.That(keyframes.Count, Is.GreaterThanOrEqualTo(2));
            foreach (var keyframe in keyframes)
            {
                var frames = ReadSamples(path, (long)keyframe.Offset).Where(s => s.Payload.Is(Frame.Descriptor))
                    .Select(s => s.Payload.Unpack<Frame>());
                Assert.That(frames.Any(f => f.Keyframe && f.FrameNumber == keyframe.FrameNumber),
                    $"The segment at {keyframe.Offset} does not hold keyframe {keyframe.FrameNumber}.");
            }
        }

        // An experiment: consecutive trials, each spawning and destroying many objects while a pooled list is
        // reordered every frame.
        [UnityTest]
        public IEnumerator RecordingTrialsUnderLoad_GivesDecodableRecordsWithoutErrors()
        {
            // Objects living less than a recorded frame are never in one, hence not recorded: bullets live two.
            var updateRate = new FileSettingsProvider().GetOrCreate<FrameRecorderModuleSettings>().UpdateRate;
            var lifetime = updateRate > 0 ? 2 / updateRate : 0;

            var list = Track(new GameObject("List")).transform;
            for (var i = 0; i < 30; i++)
                new GameObject("Item " + i).transform.SetParent(list, false);

            for (var trial = 0; trial < 2; trial++)
            {
                var name = $"{RecordName}_Trial{trial}";
                PlumeRecorder.StartRecording(name);

                var spawned = new Queue<(GameObject Bullet, float Time)>();
                var nSpawned = 0;
                for (var frame = 0; frame < 120; frame++)
                {
                    for (var i = 0; i < 20; i++, nSpawned++)
                        spawned.Enqueue((new GameObject("Bullet"), Time.unscaledTime));
                    while (Time.unscaledTime - spawned.Peek().Time > lifetime)
                        Object.Destroy(spawned.Dequeue().Bullet);
                    list.GetChild(0).SetAsLastSibling();
                    yield return null;
                }

                yield return Wait(PlumeRecorder.StopRecording());
                foreach (var (bullet, _) in spawned)
                    Object.Destroy(bullet);

                var path = Directory.GetFiles(Application.persistentDataPath, name + "_*.plm").Single();
                var nCreated = ReadSamples(path, 0).SelectMany(SampleTypes).Count(t => t == "GameObjectCreate");
                Assert.That(nCreated, Is.GreaterThanOrEqualTo(nSpawned), $"Objects of trial {trial} are missing.");
            }

            Assert.That(_errors, Is.Empty, "Errors were logged while recording.");
        }

        private IEnumerator PlayScenario(float duration)
        {
            var light = Track(new GameObject("Light")).AddComponent<Light>();

            var crates = Track(new GameObject("Crates")).transform;
            var template = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Track(template).SetActive(false);
            GameObject.CreatePrimitive(PrimitiveType.Sphere).transform.SetParent(template.transform, false);

            GameObject SpawnCrate()
            {
                var crate = Object.Instantiate(template, crates);
                crate.SetActive(true);
                crate.GetComponent<Renderer>().material.color = Random.ColorHSV();
                return crate;
            }

            var spawned = new Queue<GameObject>();
            for (var i = 0; i < 5; i++)
                spawned.Enqueue(SpawnCrate());

            var canvas = Track(new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler))).GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var text = new GameObject("Score", typeof(Text)).GetComponent<Text>();
            text.transform.SetParent(canvas.transform, false);
            var image = new GameObject("Health", typeof(Image)).GetComponent<Image>();
            image.transform.SetParent(canvas.transform, false);
            var button = new GameObject("Restart", typeof(Image), typeof(Button)).GetComponent<Button>();
            button.transform.SetParent(canvas.transform, false);

            var particles = Track(new GameObject("Particles")).AddComponent<ParticleSystem>();
            particles.Play();

            var mesh = new Mesh { vertices = new[] { Vector3.zero, Vector3.up, Vector3.right } };
            mesh.triangles = new[] { 0, 1, 2 };
            var meshObject = Track(new GameObject("Procedural", typeof(MeshFilter), typeof(MeshRenderer)));
            meshObject.GetComponent<MeshFilter>().sharedMesh = mesh;

            var persistent = Track(new GameObject("Persistent"));
            Object.DontDestroyOnLoad(persistent);

            var extraScene = SceneManager.CreateScene("PlumeScenarioExtra");

            var second = 0;
            for (var time = 0f; time < duration; time += Time.deltaTime)
            {
                light.intensity = 1 + Mathf.Sin(time);
                foreach (Transform crate in crates)
                    crate.Rotate(Vector3.up, 90 * Time.deltaTime);
                image.fillAmount = Mathf.Repeat(time, 1);

                if (time >= second)
                {
                    // Every second, the oldest crate is replaced and the newest goes first.
                    Object.Destroy(spawned.Dequeue());
                    var crate = SpawnCrate();
                    crate.transform.SetAsFirstSibling();
                    spawned.Enqueue(crate);
                    text.text = $"Score {second}";

                    switch (second)
                    {
                        case 1:
                            button.onClick.Invoke();
                            mesh.vertices = new[] { Vector3.zero, Vector3.up * 2, Vector3.right };
                            break;
                        case 2:
                            mesh.UploadMeshData(true);
                            var moved = SpawnCrate();
                            moved.transform.SetParent(null);
                            SceneManager.MoveGameObjectToScene(moved, extraScene);
                            break;
                        case 3:
                            particles.Stop();
                            crate.transform.SetParent(meshObject.transform);
                            break;
                        case 4:
                            yield return SceneManager.UnloadSceneAsync(extraScene);
                            break;
                    }

                    second++;
                }

                yield return null;
            }
        }

        private GameObject Track(GameObject go)
        {
            _created.Add(go);
            return go;
        }

        private void OnLog(string message, string stackTrace, LogType type)
        {
            if (type is LogType.Error or LogType.Exception or LogType.Assert)
                _errors.Add($"{type}: {message}\n{stackTrace}");
        }

        private static IEnumerator Wait(System.Threading.Tasks.Task task)
        {
            yield return new WaitUntil(() => task.IsCompleted);
        }

        private static IEnumerable<string> SampleTypes(PackedSample sample)
        {
            var urls = sample.Payload.Is(Frame.Descriptor)
                ? sample.Payload.Unpack<Frame>().Data.Select(data => data.TypeUrl)
                : new[] { sample.Payload.TypeUrl };
            return urls.Select(url => url[(url.LastIndexOf('.') + 1)..]);
        }

        // Every sample from the offset of a segment on, each segment being an LZ4 frame.
        private static List<PackedSample> ReadSamples(string path, long offset)
        {
            using var file = File.OpenRead(path);
            file.Position = offset;
            using var data = new MemoryStream();
            while (file.Position < file.Length)
            {
                using var decoder = LZ4Stream.Decode(file, leaveOpen: true);
                decoder.CopyTo(data);
            }

            data.Position = 0;
            var input = new CodedInputStream(data);
            var samples = new List<PackedSample>();
            while (!input.IsAtEnd)
            {
                var sample = new PackedSample();
                input.ReadMessage(sample);
                samples.Add(sample);
            }

            return samples;
        }

        private static RecordMetrics ReadMetrics(string path)
        {
            using var meta = File.OpenRead(path + ".meta");
            PLUME.Sample.RecordMetadata.Parser.ParseDelimitedFrom(meta);
            return RecordMetrics.Parser.ParseDelimitedFrom(meta);
        }

        private static void DeleteRecords()
        {
            foreach (var file in Directory.GetFiles(Application.persistentDataPath, RecordName + "_*"))
                File.Delete(file);
        }
    }
}
