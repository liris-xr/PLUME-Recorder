using System;
using System.Collections.Generic;
using PLUME.Base.Hooks;
using PLUME.Core;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Sample.Unity;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Scripting;
using static PLUME.Core.Utils.SampleUtils;
using MeshFrameData = PLUME.Base.Module.Unity.Common.ComponentFrameData<PLUME.Sample.Unity.MeshCreate,
    PLUME.Sample.Unity.MeshDestroy, PLUME.Sample.Unity.MeshUpdate, Google.Protobuf.WellKnownTypes.Empty>;

namespace PLUME.Base.Module.Unity.MeshFilter
{
    /// <summary>
    /// Records the meshes not in the bundle, with their data: created at runtime (mesh filter instances, new meshes,
    /// copies), embedded in a scene or generated (e.g. by a package, in the editor or at build time), recorded once
    /// the record refers to them. Also records the data of the meshes changed at runtime, read once per frame whatever
    /// the number of changes.
    /// </summary>
    [Preserve]
    public class MeshRecorderModule : FrameDataRecorderModule<MeshFrameData>, IUnbundledAssetRecorderModule
    {
        private const int UVChannelCount = 8;

        // The mesh each runtime mesh was copied from, if any.
        private readonly Dictionary<Mesh, Mesh> _runtimeMeshes = new();
        private readonly List<(Mesh Mesh, Mesh Source)> _pendingCreations = new();
        private readonly HashSet<Mesh> _changedMeshes = new();

        // Meshes whose data was recorded, read again at keyframes: asset meshes changed at runtime too.
        private readonly HashSet<Mesh> _recordedMeshes = new();

        // The last data of the recorded meshes that are no longer readable, recorded again at keyframes.
        private readonly Dictionary<Mesh, MeshUpdate> _unreadableMeshData = new();

        // Copied into canvas renderers, whose content the UI modules record: often refilled every frame (UGUI's shared
        // mesh), their data is not recorded.
        private readonly HashSet<Mesh> _canvasMeshes = new();

        private readonly List<MeshCreate> _createSamples = new();
        private readonly List<MeshDestroy> _destroySamples = new();
        private readonly List<MeshUpdate> _updateSamples = new();

        private readonly List<Vector2> _vector2s = new();
        private readonly List<Vector3> _vector3s = new();
        private readonly List<Vector4> _vector4s = new();
        private readonly List<Color> _colors = new();
        private readonly List<int> _indices = new();

        protected override void OnCreate(RecorderContext ctx)
        {
            base.OnCreate(ctx);

            MeshHooks.OnCreated += (mesh, source) =>
            {
                if (ctx.IsRecordingWith(this))
                    _pendingCreations.Add((mesh, source));
            };
            MeshHooks.OnChanged += mesh =>
            {
                if (ctx.IsRecordingWith(this))
                    _changedMeshes.Add(mesh);
            };
            MeshHooks.OnSetToCanvasRenderer += mesh =>
            {
                if (ctx.IsRecordingWith(this))
                    _canvasMeshes.Add(mesh);
            };
            MeshHooks.OnBecomingUnreadable += mesh =>
            {
                if (!ctx.IsRecordingWith(this) || IsEngineMesh(mesh))
                    return;

                var changed = _changedMeshes.Remove(mesh);
                if (!changed && !_recordedMeshes.Contains(mesh))
                    return;

                var data = ReadMesh(mesh);
                _unreadableMeshData[mesh] = data;
                _recordedMeshes.Add(mesh);
                if (changed)
                    _updateSamples.Add(data);
            };
            UnbundledAssetDeclared += asset =>
            {
                if (asset is Mesh mesh && ctx.IsRecordingWith(this))
                    RecordUnbundled(mesh);
            };
            ObjectHooks.OnInstantiated += (original, instance) =>
            {
                if (instance is Mesh mesh && ctx.IsRecordingWith(this))
                    _pendingCreations.Add((mesh, (Mesh)original));
            };
            ObjectHooks.OnBeforeDestroyed += (obj, _) =>
            {
                if (obj is not Mesh mesh || !ctx.IsRecordingWith(this))
                    return;

                _unreadableMeshData.Remove(mesh);
                _canvasMeshes.Remove(mesh);
                if (_runtimeMeshes.Remove(mesh))
                    _destroySamples.Add(new MeshDestroy { Mesh = GetAssetIdentifierPayload(mesh) });
            };
        }

        // Created at once, whatever its hide flags since the record uses it: a copy's source, declared by the copy's
        // creation, is then created before the copy.
        private void RecordUnbundled(Mesh mesh)
        {
            if (_runtimeMeshes.ContainsKey(mesh) || _canvasMeshes.Contains(mesh))
                return;

            // A mesh created during the frame is created from its source; any other, e.g. a scene's, with its data.
            var pending = _pendingCreations.FindIndex(creation => creation.Mesh == mesh);
            var source = pending >= 0 ? _pendingCreations[pending].Source : null;
            if (pending < 0)
                _changedMeshes.Add(mesh);

            _runtimeMeshes.Add(mesh, source);
            RecordCreation(mesh, source);
        }

        // Created by the engine (with hide flags, e.g. by the render pipeline) and unused by the record.
        private bool IsEngineMesh(Mesh mesh) => mesh.hideFlags != HideFlags.None && !_runtimeMeshes.ContainsKey(mesh);

        protected override void OnStopRecording(RecorderContext ctx)
        {
            base.OnStopRecording(ctx);
            _runtimeMeshes.Clear();
            _pendingCreations.Clear();
            _changedMeshes.Clear();
            _recordedMeshes.Clear();
            _unreadableMeshData.Clear();
            _canvasMeshes.Clear();
            ClearSamples();
        }

        protected override MeshFrameData CollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            // Engine meshes (with hide flags, e.g. created by the render pipeline) are ignored.
            foreach (var (mesh, source) in _pendingCreations)
            {
                if (mesh != null && mesh.hideFlags == HideFlags.None && !_canvasMeshes.Contains(mesh) &&
                    _runtimeMeshes.TryAdd(mesh, source))
                    RecordCreation(mesh, source);
            }

            foreach (var mesh in _changedMeshes)
            {
                try
                {
                    RecordData(mesh);
                }
                catch (Exception e)
                {
                    ModuleFaults.ReportObjectFailure(this, nameof(RecordData), e);
                }
            }

            _pendingCreations.Clear();
            _changedMeshes.Clear();

            var frameData = MeshFrameData.Pool.Get();
            frameData.AddCreateSamples(_createSamples);
            frameData.AddDestroySamples(_destroySamples);
            frameData.AddUpdateSamples(_updateSamples);
            return frameData;
        }

        private void RecordData(Mesh mesh)
        {
            if (mesh == null || IsEngineMesh(mesh) || _canvasMeshes.Contains(mesh))
                return;

            // Its data is only on the GPU (UploadMeshData(true)): its last recorded data stays.
            if (!mesh.isReadable)
            {
                ErrorReporter.Warn($"{nameof(MeshRecorderModule)}.NotReadable.{mesh.name}",
                    $"The mesh '{mesh.name}' was changed but is not readable: the change is not recorded.");
                return;
            }

            _updateSamples.Add(ReadMesh(mesh));
            _recordedMeshes.Add(mesh);
        }

        private void RecordCreation(Mesh mesh, Mesh source)
        {
            var sample = new MeshCreate { Mesh = GetAssetIdentifierPayload(mesh) };
            if (source != null)
                sample.Source = GetAssetIdentifierPayload(source);
            _createSamples.Add(sample);
        }

        // The runtime meshes are created again with their data.
        protected override void OnKeyframe(RecorderContext ctx)
        {
            base.OnKeyframe(ctx);

            foreach (var (mesh, source) in _runtimeMeshes)
            {
                if (mesh != null)
                    RecordCreation(mesh, source);
            }

            _recordedMeshes.RemoveWhere(mesh => mesh == null);
            foreach (var mesh in _recordedMeshes)
            {
                if (_unreadableMeshData.TryGetValue(mesh, out var data))
                    _updateSamples.Add(data);
                else
                    _changedMeshes.Add(mesh);
            }
        }

        protected override void AfterCollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            base.AfterCollectFrameData(frameInfo, ctx);
            ClearSamples();
        }

        private void ClearSamples()
        {
            _createSamples.Clear();
            _destroySamples.Clear();
            _updateSamples.Clear();
        }

        private MeshUpdate ReadMesh(Mesh mesh)
        {
            var sample = new MeshUpdate { Mesh = GetAssetIdentifierPayload(mesh), Bounds = mesh.bounds.ToPayload() };

            mesh.GetVertices(_vector3s);
            AddRange(sample.Vertices, _vector3s);
            mesh.GetNormals(_vector3s);
            AddRange(sample.Normals, _vector3s);
            mesh.GetTangents(_vector4s);
            AddRange(sample.Tangents, _vector4s);

            mesh.GetColors(_colors);
            foreach (var color in _colors)
            {
                sample.Colors.Add(color.r);
                sample.Colors.Add(color.g);
                sample.Colors.Add(color.b);
                sample.Colors.Add(color.a);
            }

            for (var channel = 0; channel < UVChannelCount; channel++)
            {
                var attribute = VertexAttribute.TexCoord0 + channel;
                if (!mesh.HasVertexAttribute(attribute))
                    continue;

                var uvs = new MeshUpdate.Types.UVChannel
                    { Channel = channel, Dimension = mesh.GetVertexAttributeDimension(attribute) };

                switch (uvs.Dimension)
                {
                    case 2:
                        mesh.GetUVs(channel, _vector2s);
                        foreach (var uv in _vector2s)
                        {
                            uvs.Values.Add(uv.x);
                            uvs.Values.Add(uv.y);
                        }

                        break;
                    case 3:
                        mesh.GetUVs(channel, _vector3s);
                        AddRange(uvs.Values, _vector3s);
                        break;
                    default:
                        mesh.GetUVs(channel, _vector4s);
                        AddRange(uvs.Values, _vector4s);
                        break;
                }

                sample.Uvs.Add(uvs);
            }

            for (var subMesh = 0; subMesh < mesh.subMeshCount; subMesh++)
            {
                mesh.GetIndices(_indices, subMesh);
                var subMeshSample = new MeshUpdate.Types.SubMesh { Topology = (int)mesh.GetTopology(subMesh) };
                foreach (var index in _indices)
                    subMeshSample.Indices.Add((uint)index);
                sample.SubMeshes.Add(subMeshSample);
            }

            return sample;
        }

        private static void AddRange(Google.Protobuf.Collections.RepeatedField<float> values, List<Vector3> vectors)
        {
            foreach (var vector in vectors)
            {
                values.Add(vector.x);
                values.Add(vector.y);
                values.Add(vector.z);
            }
        }

        private static void AddRange(Google.Protobuf.Collections.RepeatedField<float> values, List<Vector4> vectors)
        {
            foreach (var vector in vectors)
            {
                values.Add(vector.x);
                values.Add(vector.y);
                values.Add(vector.z);
                values.Add(vector.w);
            }
        }
    }
}
