using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using K4os.Compression.LZ4.Streams;
using NUnit.Framework;
using PLUME.Core.Recorder;
using PLUME.Core.Settings;
using PLUME.Sample;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif
#if INPUT_SYSTEM_ENABLED
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using InputActionSample = PLUME.Sample.Unity.InputAction;
#endif
using Frame = PLUME.Sample.Unity.Frame;
using GameObjectCreate = PLUME.Sample.Unity.GameObjectCreate;
using GameObjectDestroy = PLUME.Sample.Unity.GameObjectDestroy;
using GameObjectUpdate = PLUME.Sample.Unity.GameObjectUpdate;
using LoadScene = PLUME.Sample.Unity.LoadScene;
using UnloadScene = PLUME.Sample.Unity.UnloadScene;
#if HDRP_ENABLED
using PLUME.Sample.Unity.HDRP;
using UnityEngine.Rendering.HighDefinition;
#endif
#if USE_XRITK_3
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using PLUME.Sample.Unity.XRITK;
#endif
using Object = UnityEngine.Object;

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
            Assert.IsTrue(PlumeRecorder.Health.ClosedCleanly);

            var path = RecordPath(RecordName);
            var types = Payloads(path).Select(p => TypeName(p.Payload)).ToHashSet();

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

            // Keyframes hold whole mesh data, or refer to whole data written before rather than repeating it.
            var allFrames = ReadSamples(path, 0).Where(s => s.Payload.Is(Frame.Descriptor))
                .Select(s => (s.Timestamp, Frame: s.Payload.Unpack<Frame>())).ToList();
            static IEnumerable<PLUME.Sample.Unity.MeshUpdate> MeshUpdates(Frame frame) => frame.Data
                .Where(data => data.Is(PLUME.Sample.Unity.MeshUpdate.Descriptor))
                .Select(data => data.Unpack<PLUME.Sample.Unity.MeshUpdate>());
            var keyframeFrames = allFrames.Where(f => f.Frame.Keyframe).Select(f => f.Frame).ToList();
            Assert.That(keyframeFrames.SelectMany(MeshUpdates).All(update => update.UnchangedFields.Count == 0));
            var references = keyframeFrames.SelectMany(f => f.Data)
                .Where(data => data.Is(PLUME.Sample.Unity.AssetDataReference.Descriptor))
                .Select(data => data.Unpack<PLUME.Sample.Unity.AssetDataReference>());
            foreach (var reference in references)
            {
                var data = MeshUpdates(allFrames.First(f => f.Timestamp == reference.Time).Frame);
                Assert.That(data.Any(update => update.Mesh.Id == reference.Asset.Id && update.UnchangedFields.Count == 0),
                    $"No whole data of mesh {reference.Asset.Id} at {reference.Time}.");
            }
        }

        // An experiment: consecutive trials, each spawning and destroying many objects while a pooled list is
        // reordered every frame.
        [UnityTest]
        public IEnumerator RecordingTrialsUnderLoad_GivesDecodableRecordsWithoutErrors()
        {

            var list = Track(new GameObject("List")).transform;
            for (var i = 0; i < 30; i++)
                new GameObject("Item " + i).transform.SetParent(list, false);

            for (var trial = 0; trial < 2; trial++)
            {
                var name = $"{RecordName}_Trial{trial}";
                PlumeRecorder.StartRecording(name);

                var spawned = new Queue<(GameObject Bullet, float Time)>();
                var nSpawned = 0;
                var previousFrameTime = Time.unscaledTime;
                for (var frame = 0; frame < 120; frame++)
                {
                    for (var i = 0; i < 20; i++, nSpawned++)
                        spawned.Enqueue((new GameObject("Bullet"), Time.unscaledTime));
                    while (previousFrameTime - spawned.Peek().Time > RecordedLifetime)
                        Object.Destroy(spawned.Dequeue().Bullet);
                    list.GetChild(0).SetAsLastSibling();
                    previousFrameTime = Time.unscaledTime;
                    yield return null;
                }

                yield return Wait(PlumeRecorder.StopRecording());
                foreach (var (bullet, _) in spawned)
                    Object.Destroy(bullet);

                var nCreated = Payloads(RecordPath(name)).Count(p => p.Payload.Is(GameObjectCreate.Descriptor));
                Assert.That(nCreated, Is.GreaterThanOrEqualTo(nSpawned), $"Objects of trial {trial} are missing.");
            }

            Assert.That(_errors, Is.Empty, "Errors were logged while recording.");
        }

        // A delegate to a hooked Unity method, here a listener, is rewritten to call the hook.
        [UnityTest]
        public IEnumerator ListenerCallingAHookedMethod_IsRecorded()
        {
            var target = Track(new GameObject("Target"));
            var toggle = Track(new GameObject("Toggle", typeof(Toggle))).GetComponent<Toggle>();
            toggle.isOn = true;
            toggle.onValueChanged.AddListener(target.SetActive);

            PlumeRecorder.StartRecording(RecordName);
            yield return null;
            toggle.isOn = false;
            yield return null;
            yield return Wait(PlumeRecorder.StopRecording());

            Assert.That(Payloads(RecordPath(RecordName)).Where(p => p.Payload.Is(GameObjectUpdate.Descriptor))
                .Select(p => p.Payload.Unpack<GameObjectUpdate>()).Any(update => update.HasActive && !update.Active));
        }

#if UNITY_EDITOR
        // A scene loaded twice, one instance unloaded, then replaced by a single load: each instance has its own
        // objects, and no object of an unloaded instance is left.
        [UnityTest]
        public IEnumerator ReloadingAScene_LeavesNoObjectOfItsPreviousInstances()
        {
            const string scenePath = "Packages/fr.liris.plume.recorder/Tests/Runtime/ReloadedScene.unity";
            IEnumerator Load(LoadSceneMode mode)
            {
                yield return EditorSceneManager.LoadSceneAsyncInPlayMode(scenePath, new LoadSceneParameters(mode));
                yield return WaitForRecordedFrame();
            }

            PlumeRecorder.StartRecording(RecordName);
            yield return Load(LoadSceneMode.Additive);
            yield return Load(LoadSceneMode.Additive);
            yield return SceneManager.UnloadSceneAsync(SceneManager.GetSceneAt(SceneManager.sceneCount - 2));
            yield return WaitForRecordedFrame();
            yield return Load(LoadSceneMode.Single);
            yield return Wait(PlumeRecorder.StopRecording());

            var sceneOf = new Dictionary<uint, int>();
            var live = new HashSet<uint>();
            var unloaded = new HashSet<int>();
            var instances = new HashSet<int>();
            foreach (var (_, payload) in Payloads(RecordPath(RecordName)))
            {
                if (payload.Is(GameObjectCreate.Descriptor))
                    live.Add(payload.Unpack<GameObjectCreate>().Id.Id);
                else if (payload.Is(GameObjectDestroy.Descriptor))
                    live.Remove(payload.Unpack<GameObjectDestroy>().Id.Id);
                else if (payload.Is(GameObjectUpdate.Descriptor) &&
                         payload.Unpack<GameObjectUpdate>() is { Scene: not null } update)
                    sceneOf[update.Id.Id] = update.Scene.RuntimeId;
                else if (payload.Is(LoadScene.Descriptor) &&
                         payload.Unpack<LoadScene>().Scene is { Name: "ReloadedScene" } scene)
                    instances.Add(scene.RuntimeId);
                else if (payload.Is(UnloadScene.Descriptor))
                    unloaded.Add(payload.Unpack<UnloadScene>().Scene.RuntimeId);
            }

            Assert.That(instances, Has.Count.EqualTo(3));
            foreach (var instance in instances)
                Assert.That(sceneOf.Count(entry => entry.Value == instance), Is.EqualTo(4),
                    "Each instance has its own Parent, Child, Root A and Root B.");
            Assert.That(live.Where(id => sceneOf.TryGetValue(id, out var scene) && unloaded.Contains(scene)),
                Is.Empty, "Objects of unloaded scenes are left.");
        }
#endif

#if INPUT_SYSTEM_ENABLED
        // Actions are timestamped with their input events: a press shorter than a frame keeps its duration.
        [UnityTest]
        public IEnumerator AShortPress_KeepsItsDuration()
        {
            // Without focus (e.g. in batch mode), keyboard input goes to the editor, not to the game's actions.
            var settings = InputSystem.settings;
            var backgroundBehavior = settings.backgroundBehavior;
            var editorInputBehavior = settings.editorInputBehaviorInPlayMode;
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            settings.editorInputBehaviorInPlayMode =
                InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;

            var keyboard = InputSystem.AddDevice<Keyboard>();
            var jump = new InputAction("PlumeTestJump", binding: "<Keyboard>/space");
            try
            {
                jump.Enable();
                PlumeRecorder.StartRecording(RecordName);
                yield return null;

                var time = InputState.currentTime;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Space), time);
                InputSystem.Update();
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(), time + 0.05);
                InputSystem.Update();
                yield return null;
                yield return Wait(PlumeRecorder.StopRecording());
            }
            finally
            {
                jump.Disable();
                InputSystem.RemoveDevice(keyboard);
                settings.backgroundBehavior = backgroundBehavior;
                settings.editorInputBehaviorInPlayMode = editorInputBehavior;
            }

            var phases = Payloads(RecordPath(RecordName)).Where(p => p.Payload.Is(InputActionSample.Descriptor))
                .Select(p => (p.Time, Action: p.Payload.Unpack<InputActionSample>()))
                .Where(p => p.Action.Name == jump.name).ToList();
            var pressed = phases.Single(p => p.Action.Phase == PLUME.Sample.Unity.InputActionPhase.Performed).Time;
            var released = phases.Single(p => p.Action.Phase == PLUME.Sample.Unity.InputActionPhase.Canceled).Time;
            Assert.That((double)(released - pressed), Is.EqualTo(50_000_000).Within(1_000));
        }
#endif

#if USE_XRITK_3
        // An object grabbed before the recording starts is recorded grabbed, as it is at every keyframe, without an
        // enter event; its release clears the interactors and is recorded as an event.
        [UnityTest]
        public IEnumerator InteractionInProgress_IsRecordedAsState()
        {
            var manager = Track(new GameObject("Manager")).AddComponent<XRInteractionManager>();
            var interactorObject = Track(new GameObject("Hand"));
            interactorObject.AddComponent<SphereCollider>().isTrigger = true;
            var interactor = interactorObject.AddComponent<XRDirectInteractor>();
            var hoverInteractor = (IXRHoverInteractor)interactor;
            var selectInteractor = (IXRSelectInteractor)interactor;
            var interactableObject = Track(new GameObject("Cup", typeof(BoxCollider)));
            var interactable = interactableObject.AddComponent<XRSimpleInteractable>();
            var hoverInteractable = (IXRHoverInteractable)interactable;
            var selectInteractable = (IXRSelectInteractable)interactable;
            yield return null;

            // Interactions are driven here, not by the manager's update.
            manager.enabled = false;
            manager.HoverEnter(hoverInteractor, hoverInteractable);
            manager.SelectEnter(selectInteractor, selectInteractable);

            PlumeRecorder.StartRecording(RecordName);
            yield return WaitForRecordedFrame();
            manager.SelectExit(selectInteractor, selectInteractable);
            manager.HoverExit(hoverInteractor, hoverInteractable);
            yield return WaitForRecordedFrame();
            yield return Wait(PlumeRecorder.StopRecording());

            var payloads = Payloads(RecordPath(RecordName)).Select(p => p.Payload).ToList();
            var states = payloads.Where(p => p.Is(XRBaseInteractableUpdate.Descriptor))
                .Select(p => p.Unpack<XRBaseInteractableUpdate>()).Where(u => u.Selecting != null).ToList();
            Assert.That(states.Select(u => (u.Hovering.Ids.Count, u.Selecting.Ids.Count)),
                Is.EqualTo(new[] { (1, 1), (0, 0) }), "Grabbed when the recording starts, then released.");

            var interactions = payloads.Where(p => p.Is(XRITKInteraction.Descriptor))
                .Select(p => p.Unpack<XRITKInteraction>().Type).ToList();
            Assert.That(interactions, Is.EquivalentTo(new[]
                { XRITKInteractionType.SelectExit, XRITKInteractionType.HoverExit }));
        }
#endif

        // Engine objects, such as HDRP's default light data, are created then hidden: they are not part of the scene.
        [UnityTest]
        public IEnumerator HiddenObjectCreatedWhileRecording_IsNotRecorded()
        {
            PlumeRecorder.StartRecording(RecordName);
            yield return null;
            Track(new GameObject("Default Hidden") { hideFlags = HideFlags.HideAndDontSave })
                .AddComponent<Light>();
            Track(new GameObject("Visible"));
            yield return WaitForRecordedFrame();
            yield return Wait(PlumeRecorder.StopRecording());

            var names = Payloads(RecordPath(RecordName)).Where(p => p.Payload.Is(GameObjectUpdate.Descriptor))
                .Select(p => p.Payload.Unpack<GameObjectUpdate>().Name).ToList();
            Assert.That(names, Does.Contain("Visible"));
            Assert.That(names, Does.Not.Contain("Default Hidden"));
        }

#if HDRP_ENABLED
        // HDRP reads a camera's physical properties from the camera, whose setters notify the camera, not its HD data.
        [UnityTest]
        public IEnumerator PhysicalCameraChange_IsRecordedWithItsHDData()
        {
            var go = Track(new GameObject("HD Camera"));
            var camera = go.AddComponent<Camera>();
            go.AddComponent<HDAdditionalCameraData>();
            camera.iso = 200;

            PlumeRecorder.StartRecording(RecordName);
            yield return WaitForRecordedFrame();
            camera.iso = 800;
            yield return WaitForRecordedFrame();
            yield return Wait(PlumeRecorder.StopRecording());

            var isos = Payloads(RecordPath(RecordName))
                .Where(p => p.Payload.Is(HDAdditionalCameraDataUpdate.Descriptor))
                .Select(p => p.Payload.Unpack<HDAdditionalCameraDataUpdate>())
                .Where(update => update.HasIso).Select(update => update.Iso).ToList();
            Assert.That(isos, Is.EqualTo(new[] { 200, 800 }));
        }
#endif

        // Meshes not in the bundle, e.g. generated by a package in the editor, are recorded with their data when the
        // record starts using them, whatever their hide flags: created before what refers to them.
        [UnityTest]
        public IEnumerator GeneratedMeshUsedWhileRecording_IsRecordedBeforeItsUsers()
        {
            Mesh Generate(string name)
            {
                var mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
                mesh.vertices = new[] { Vector3.zero, Vector3.up, Vector3.right };
                mesh.triangles = new[] { 0, 1, 2 };
                _created.Add(mesh);
                return mesh;
            }

            var rendered = Generate("Rendered");
            var collided = Generate("Collided");

            PlumeRecorder.StartRecording(RecordName);
            yield return WaitForRecordedFrame();
            Track(new GameObject("Rendered", typeof(MeshFilter), typeof(MeshRenderer))).GetComponent<MeshFilter>()
                .sharedMesh = rendered;
            Track(new GameObject("Collided")).AddComponent<MeshCollider>().sharedMesh = collided;
            yield return WaitForRecordedFrame();
            yield return Wait(PlumeRecorder.StopRecording());

            Assert.That(_errors, Is.Empty, "Errors were logged while recording.");

            var created = new HashSet<uint>();
            var vertexCounts = new Dictionary<uint, int>();
            var used = new List<uint>();
            foreach (var (_, payload) in Payloads(RecordPath(RecordName)))
            {
                if (payload.Is(PLUME.Sample.Unity.MeshCreate.Descriptor))
                    created.Add(payload.Unpack<PLUME.Sample.Unity.MeshCreate>().Mesh.Id);
                else if (payload.Is(PLUME.Sample.Unity.MeshUpdate.Descriptor))
                {
                    var update = payload.Unpack<PLUME.Sample.Unity.MeshUpdate>();
                    vertexCounts[update.Mesh.Id] = update.Vertices.Count / 3;
                }
                else if (payload.Is(PLUME.Sample.Unity.MeshFilterUpdate.Descriptor))
                    used.Add(payload.Unpack<PLUME.Sample.Unity.MeshFilterUpdate>().Mesh?.Id ?? 0);
                else if (payload.Is(PLUME.Sample.Unity.MeshColliderUpdate.Descriptor))
                    used.Add(payload.Unpack<PLUME.Sample.Unity.MeshColliderUpdate>().SharedMesh?.Id ?? 0);
                else
                    continue;

                Assert.That(used.Where(id => id != 0), Is.SubsetOf(created), "A mesh is used before its creation.");
            }

            var generated = used.Where(id => id != 0).Distinct().ToList();
            Assert.That(generated, Has.Count.EqualTo(2));
            Assert.That(generated.Select(id => vertexCounts.GetValueOrDefault(id)), Is.All.EqualTo(3));
        }

        // A generated skinned mesh is recorded with what deforms it: bone weights, bind poses and blend shapes, whose
        // frames hold only the vertices they move.
        [UnityTest]
        public IEnumerator GeneratedSkinnedMesh_IsRecordedWithItsSkinning()
        {
            var mesh = new Mesh { name = "Skinned" };
            mesh.vertices = new[] { Vector3.zero, Vector3.up, Vector3.right };
            mesh.triangles = new[] { 0, 1, 2 };
            mesh.boneWeights = new[]
            {
                new BoneWeight { boneIndex0 = 0, weight0 = 1 },
                new BoneWeight { boneIndex0 = 0, weight0 = 0.75f, boneIndex1 = 1, weight1 = 0.25f },
                new BoneWeight { boneIndex0 = 1, weight0 = 1 }
            };
            mesh.bindposes = new[] { Matrix4x4.identity, Matrix4x4.Translate(Vector3.up) };
            mesh.AddBlendShapeFrame("Raise", 100, new[] { Vector3.zero, Vector3.up * 0.5f, Vector3.zero }, null, null);
            _created.Add(mesh);

            PlumeRecorder.StartRecording(RecordName);
            yield return WaitForRecordedFrame();
            var root = Track(new GameObject("Rig")).transform;
            var renderer = new GameObject("Skin", typeof(SkinnedMeshRenderer)).GetComponent<SkinnedMeshRenderer>();
            renderer.transform.SetParent(root);
            var bone = new GameObject("Bone").transform;
            bone.SetParent(root);
            renderer.bones = new[] { root, bone };
            renderer.sharedMesh = mesh;
            yield return WaitForRecordedFrame();
            yield return Wait(PlumeRecorder.StopRecording());

            Assert.That(_errors, Is.Empty, "Errors were logged while recording.");

            var update = Payloads(RecordPath(RecordName)).Select(p => p.Payload)
                .Where(p => p.Is(PLUME.Sample.Unity.MeshUpdate.Descriptor))
                .Select(p => p.Unpack<PLUME.Sample.Unity.MeshUpdate>()).First();
            Assert.That(update.BonesPerVertex, Is.EqualTo(new uint[] { 1, 2, 1 }));
            Assert.That(update.BoneIndices, Is.EqualTo(new uint[] { 0, 0, 1, 1 }));
            Assert.That(update.BoneWeights, Is.EqualTo(new[] { 1, 0.75f, 0.25f, 1 }));
            Assert.That(update.BindPoses, Has.Count.EqualTo(32));
            Assert.That(update.BindPoses[29], Is.EqualTo(1), "The second bind pose translates up (m13).");

            var frame = update.BlendShapes.Single(shape => shape.Name == "Raise").Frames.Single();
            Assert.That(frame.Weight, Is.EqualTo(100));
            Assert.That(frame.Indices, Is.EqualTo(new uint[] { 1 }));
            Assert.That(frame.DeltaVertices, Is.EqualTo(new[] { 0, 0.5f, 0 }));
            Assert.That(frame.DeltaNormals, Is.Empty);
        }

        // A material not in the bundle, e.g. embedded in a scene, is recorded with its state when the record starts using
        // it, before what refers to it. Hidden, as a scene's material, it is not among those created at runtime that the
        // recording records from its start.
        [UnityTest]
        public IEnumerator UnbundledMaterialUsedWhileRecording_IsRecordedBeforeItsUsers()
        {
            var material = new Material(Shader.Find("Hidden/Internal-Colored")) { hideFlags = HideFlags.HideInHierarchy };
            material.color = Color.red;
            _created.Add(material);

            PlumeRecorder.StartRecording(RecordName);
            yield return WaitForRecordedFrame();
            Track(GameObject.CreatePrimitive(PrimitiveType.Cube)).GetComponent<Renderer>().sharedMaterial = material;
            yield return WaitForRecordedFrame();
            yield return Wait(PlumeRecorder.StopRecording());

            Assert.That(_errors, Is.Empty, "Errors were logged while recording.");

            var unbundled = new HashSet<uint>();
            var created = new HashSet<uint>();
            var colored = new HashSet<uint>();
            var used = new HashSet<uint>();
            foreach (var (_, payload) in Payloads(RecordPath(RecordName)))
            {
                if (payload.Is(PLUME.Sample.Unity.AssetDeclaration.Descriptor))
                {
                    var declaration = payload.Unpack<PLUME.Sample.Unity.AssetDeclaration>();
                    if (declaration.AssetBundlePath == "")
                        unbundled.Add(declaration.Id);
                }
                else if (payload.Is(PLUME.Sample.Unity.MaterialCreate.Descriptor))
                    created.Add(payload.Unpack<PLUME.Sample.Unity.MaterialCreate>().Material.Id);
                else if (payload.Is(PLUME.Sample.Unity.MaterialUpdate.Descriptor))
                {
                    var update = payload.Unpack<PLUME.Sample.Unity.MaterialUpdate>();
                    if (update.Properties.Any(property => property.Name == "_Color" && property.ColorValue?.R == 1))
                        colored.Add(update.Material.Id);
                }
                else if (payload.Is(PLUME.Sample.Unity.RendererUpdate.Descriptor) &&
                         payload.Unpack<PLUME.Sample.Unity.RendererUpdate>().Materials is { } materials)
                {
                    foreach (var id in materials.Ids.Select(id => id.Id).Where(unbundled.Contains))
                    {
                        Assert.That(created, Does.Contain(id), "A material is used before its creation.");
                        used.Add(id);
                    }
                }
            }

            Assert.That(used, Has.Count.EqualTo(1));
            Assert.That(colored, Is.SupersetOf(used), "The material was created without its color.");
        }

        // A mesh deformed every frame records, after its whole data, only what changes: here its vertices.
        [UnityTest]
        public IEnumerator DeformedMesh_RecordsOnlyWhatChanges()
        {
            var mesh = new Mesh { name = "Deformed" };
            var vertices = new[] { Vector3.zero, Vector3.up, Vector3.right };
            mesh.vertices = vertices;
            mesh.uv = new[] { Vector2.zero, Vector2.up, Vector2.right };
            mesh.triangles = new[] { 0, 1, 2 };
            mesh.RecalculateNormals();
            _created.Add(mesh);

            PlumeRecorder.StartRecording(RecordName);
            Track(new GameObject("Deformed", typeof(MeshFilter), typeof(MeshRenderer))).GetComponent<MeshFilter>()
                .sharedMesh = mesh;
            for (var frame = 1; frame <= 10; frame++)
            {
                vertices[1] = Vector3.up * (1 + frame);
                mesh.vertices = vertices;
                yield return WaitForRecordedFrame();
            }

            yield return Wait(PlumeRecorder.StopRecording());

            Assert.That(_errors, Is.Empty, "Errors were logged while recording.");

            var updates = Payloads(RecordPath(RecordName)).Select(p => p.Payload)
                .Where(p => p.Is(PLUME.Sample.Unity.MeshUpdate.Descriptor))
                .Select(p => p.Unpack<PLUME.Sample.Unity.MeshUpdate>()).ToList();
            Assert.That(updates[0].UnchangedFields, Is.Empty, "The first update holds the whole data.");
            Assert.That(updates[0].Normals, Is.Not.Empty);

            var changes = updates.Skip(1).ToList();
            Assert.That(changes, Has.Count.GreaterThanOrEqualTo(5));
            foreach (var update in changes)
            {
                Assert.That(update.Vertices, Has.Count.EqualTo(9));
                Assert.That(update.Normals, Is.Empty);
                Assert.That(update.Uvs, Is.Empty);
                Assert.That(update.SubMeshes, Is.Empty);
                Assert.That(update.UnchangedFields, Is.SupersetOf(new[]
                {
                    PLUME.Sample.Unity.MeshUpdate.NormalsFieldNumber, PLUME.Sample.Unity.MeshUpdate.UvsFieldNumber,
                    PLUME.Sample.Unity.MeshUpdate.SubMeshesFieldNumber
                }));
                Assert.That(update.UnchangedFields, Has.No.Member(PLUME.Sample.Unity.MeshUpdate.VerticesFieldNumber));
            }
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

        // Objects living less than a recorded frame are never in one, hence not recorded. The recorder records at the
        // first frame after each of its intervals: a change lasting twice its interval, and one more frame, has been in
        // a recorded frame, even when that frame came late.
        private static float RecordedLifetime
        {
            get
            {
                var updateRate = new FileSettingsProvider().GetOrCreate<FrameRecorderModuleSettings>().UpdateRate;
                return updateRate > 0 ? 2 / updateRate : 0;
            }
        }

        private static IEnumerator WaitForRecordedFrame()
        {
            yield return new WaitForSecondsRealtime(RecordedLifetime);
            yield return null;
        }

        private static IEnumerator Wait(System.Threading.Tasks.Task task)
        {
            yield return new WaitUntil(() => task.IsCompleted);
        }

        private static string RecordPath(string name) =>
            Directory.GetFiles(Application.persistentDataPath, name + "_*.plm").Single();

        // Every sample of the record with its timestamp, a frame's samples having the frame's.
        private static IEnumerable<(ulong Time, Any Payload)> Payloads(string path) =>
            ReadSamples(path, 0).SelectMany(sample => sample.Payload.Is(Frame.Descriptor)
                ? sample.Payload.Unpack<Frame>().Data.Select(data => (sample.Timestamp, data))
                : new[] { (sample.Timestamp, sample.Payload) });

        private static string TypeName(Any payload) => payload.TypeUrl[(payload.TypeUrl.LastIndexOf('.') + 1)..];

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
