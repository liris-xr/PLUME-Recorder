using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Google.Protobuf.Collections;
using PLUME.Base.Hooks;
using PLUME.Core;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Sample.Unity;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Scripting;
using static PLUME.Core.Utils.SampleUtils;
using MeshFrameData = PLUME.Base.Module.Unity.Common.ComponentFrameData<PLUME.Sample.Unity.MeshCreate,
    PLUME.Sample.Unity.MeshDestroy, PLUME.Sample.Unity.MeshUpdate, PLUME.Sample.Unity.AssetDataReference>;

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

        // The mesh each runtime mesh was copied from, if any, and its identifier, which a destroyed mesh no longer gives.
        private readonly Dictionary<Mesh, (Mesh Source, AssetIdentifier Id)> _runtimeMeshes = new();
        private readonly List<Mesh> _destroyedWithoutHook = new();
        private readonly List<(Mesh Mesh, Mesh Source)> _pendingCreations = new();
        private readonly HashSet<Mesh> _changedMeshes = new();

        // The data last read of each recorded mesh, asset meshes changed at runtime too: a change records only what
        // differs from it. Read once per change, also before a mesh becomes unreadable.
        private readonly Dictionary<Mesh, MeshUpdate> _recordedData = new();

        // The time of the frame holding the last whole data of each mesh, which keyframes refer to rather than repeating
        // it, unless only changes were recorded since: then keyframes record it whole.
        private readonly Dictionary<Mesh, ulong> _dataTimes = new();
        private readonly HashSet<Mesh> _changedSinceWhole = new();
        private readonly HashSet<Mesh> _wholeRecorded = new();

        // Keyframes record whole data.
        private bool _keyframe;

        // Copied into canvas renderers, whose content the UI modules record: often refilled every frame (UGUI's shared
        // mesh), their data is not recorded.
        private readonly HashSet<Mesh> _canvasMeshes = new();

        private readonly List<MeshCreate> _createSamples = new();
        private readonly List<MeshDestroy> _destroySamples = new();
        private readonly List<MeshUpdate> _updateSamples = new();
        private readonly List<AssetDataReference> _dataReferences = new();

        private readonly List<Matrix4x4> _bindPoses = new();
        // One per element type.
        private readonly Dictionary<Type, object> _buffers = new();
        private Vector3[] _deltaVertices = Array.Empty<Vector3>();
        private Vector3[] _deltaNormals = Array.Empty<Vector3>();
        private Vector3[] _deltaTangents = Array.Empty<Vector3>();
        private readonly List<uint> _moved = new();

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
                // Its change is read while it still can be.
                if (ctx.IsRecordingWith(this) && !IsEngineMesh(mesh) && _changedMeshes.Remove(mesh))
                    RecordData(mesh);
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
                if (obj is Mesh mesh && ctx.IsRecordingWith(this))
                    Forget(mesh);
            };
        }

        // Recorded destroyed if it is a runtime mesh.
        private void Forget(Mesh mesh)
        {
            _recordedData.Remove(mesh);
            _dataTimes.Remove(mesh);
            _changedSinceWhole.Remove(mesh);
            _wholeRecorded.Remove(mesh);
            _canvasMeshes.Remove(mesh);
            if (_runtimeMeshes.Remove(mesh, out var runtimeMesh))
                _destroySamples.Add(new MeshDestroy { Mesh = runtimeMesh.Id });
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

            AddRuntimeMesh(mesh, source);
        }

        private void AddRuntimeMesh(Mesh mesh, Mesh source)
        {
            // Added before its creation is recorded, which declares it: its declaration then finds it recorded.
            _runtimeMeshes.Add(mesh, (source, null));
            _runtimeMeshes[mesh] = (source, RecordCreation(mesh, source));
        }

        // Created by the engine (with hide flags, e.g. by the render pipeline) and unused by the record.
        private bool IsEngineMesh(Mesh mesh) => mesh.hideFlags != HideFlags.None && !_runtimeMeshes.ContainsKey(mesh);

        protected override void OnStopRecording(RecorderContext ctx)
        {
            base.OnStopRecording(ctx);
            _runtimeMeshes.Clear();
            _destroyedWithoutHook.Clear();
            _pendingCreations.Clear();
            _changedMeshes.Clear();
            _recordedData.Clear();
            _dataTimes.Clear();
            _changedSinceWhole.Clear();
            _wholeRecorded.Clear();
            _buffers.Clear();
            _canvasMeshes.Clear();
            ClearSamples();
        }

        // Runtime meshes destroyed without the hook (e.g. by the engine, with their scene or unhooked code) are recorded
        // destroyed in the frame that finds them.
        protected override void BeforeCollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            base.BeforeCollectFrameData(frameInfo, ctx);

            foreach (var mesh in _runtimeMeshes.Keys)
            {
                if (mesh == null)
                    _destroyedWithoutHook.Add(mesh);
            }

            foreach (var mesh in _destroyedWithoutHook)
                Forget(mesh);
            _destroyedWithoutHook.Clear();
        }

        protected override MeshFrameData CollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            // Engine meshes (with hide flags, e.g. created by the render pipeline) are ignored.
            foreach (var (mesh, source) in _pendingCreations)
            {
                if (mesh != null && mesh.hideFlags == HideFlags.None && !_canvasMeshes.Contains(mesh) &&
                    !_runtimeMeshes.ContainsKey(mesh))
                    AddRuntimeMesh(mesh, source);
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

            foreach (var mesh in _wholeRecorded)
                _dataTimes[mesh] = frameInfo.Timestamp;
            _wholeRecorded.Clear();

            var frameData = MeshFrameData.Pool.Get();
            frameData.AddCreateSamples(_createSamples);
            frameData.AddDestroySamples(_destroySamples);
            frameData.AddUpdateSamples(_updateSamples);
            frameData.AddEventSamples(_dataReferences);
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

            var data = ReadMesh(mesh);
            var changes = !_keyframe && _recordedData.TryGetValue(mesh, out var previous) ? Changes(previous, data) : null;
            _recordedData[mesh] = data;

            if (changes == null)
            {
                _updateSamples.Add(data);
                _wholeRecorded.Add(mesh);
                _changedSinceWhole.Remove(mesh);
            }
            else if (changes.UnchangedFields.Count < AllFieldsUnchanged)
            {
                _updateSamples.Add(changes);
                _changedSinceWhole.Add(mesh);
            }
        }

        // The fields Changes compares, all left out when nothing changed.
        private const int AllFieldsUnchanged = 12;

        /// <summary>
        /// What changed since the previous data, the rest left out: null to record the whole data when the layout
        /// changed (vertex count, attributes present, UV channels), as the viewer does not remove what is left out.
        /// </summary>
        private static MeshUpdate Changes(MeshUpdate previous, MeshUpdate data)
        {
            static bool Present<T>(RepeatedField<T> values) => values.Count > 0;

            if (previous.Vertices.Count != data.Vertices.Count ||
                Present(previous.Normals) != Present(data.Normals) ||
                Present(previous.Tangents) != Present(data.Tangents) ||
                Present(previous.Colors) != Present(data.Colors) ||
                Present(previous.BonesPerVertex) != Present(data.BonesPerVertex) ||
                previous.Uvs.Count != data.Uvs.Count)
                return null;

            for (var i = 0; i < data.Uvs.Count; i++)
            {
                if (previous.Uvs[i].Channel != data.Uvs[i].Channel || previous.Uvs[i].Dimension != data.Uvs[i].Dimension)
                    return null;
            }

            var changes = new MeshUpdate { Mesh = data.Mesh };

            void Take<T>(int field, RepeatedField<T> before, RepeatedField<T> now, RepeatedField<T> target)
            {
                if (before.Equals(now))
                    changes.UnchangedFields.Add(field);
                else
                    target.AddRange(now);
            }

            Take(MeshUpdate.VerticesFieldNumber, previous.Vertices, data.Vertices, changes.Vertices);
            Take(MeshUpdate.NormalsFieldNumber, previous.Normals, data.Normals, changes.Normals);
            Take(MeshUpdate.TangentsFieldNumber, previous.Tangents, data.Tangents, changes.Tangents);
            Take(MeshUpdate.ColorsFieldNumber, previous.Colors, data.Colors, changes.Colors);
            Take(MeshUpdate.UvsFieldNumber, previous.Uvs, data.Uvs, changes.Uvs);
            Take(MeshUpdate.SubMeshesFieldNumber, previous.SubMeshes, data.SubMeshes, changes.SubMeshes);
            Take(MeshUpdate.BindPosesFieldNumber, previous.BindPoses, data.BindPoses, changes.BindPoses);
            Take(MeshUpdate.BlendShapesFieldNumber, previous.BlendShapes, data.BlendShapes, changes.BlendShapes);

            if (Equals(previous.Bounds, data.Bounds))
                changes.UnchangedFields.Add(MeshUpdate.BoundsFieldNumber);
            else
                changes.Bounds = data.Bounds;

            // The skinning fields go together.
            if (previous.BonesPerVertex.Equals(data.BonesPerVertex) && previous.BoneIndices.Equals(data.BoneIndices) &&
                previous.BoneWeights.Equals(data.BoneWeights))
            {
                changes.UnchangedFields.Add(MeshUpdate.BonesPerVertexFieldNumber);
                changes.UnchangedFields.Add(MeshUpdate.BoneIndicesFieldNumber);
                changes.UnchangedFields.Add(MeshUpdate.BoneWeightsFieldNumber);
            }
            else
            {
                changes.BonesPerVertex.AddRange(data.BonesPerVertex);
                changes.BoneIndices.AddRange(data.BoneIndices);
                changes.BoneWeights.AddRange(data.BoneWeights);
            }

            return changes;
        }

        private AssetIdentifier RecordCreation(Mesh mesh, Mesh source)
        {
            var sample = new MeshCreate { Mesh = GetAssetIdentifierPayload(mesh) };
            if (source != null)
                sample.Source = GetAssetIdentifierPayload(source);
            _createSamples.Add(sample);
            return sample.Mesh;
        }

        // The runtime meshes are created again, referring to their whole data, or recording it whole if only changes were
        // recorded since.
        protected override void OnKeyframe(RecorderContext ctx)
        {
            base.OnKeyframe(ctx);
            _keyframe = true;

            foreach (var (mesh, (source, _)) in _runtimeMeshes)
            {
                if (mesh != null)
                    RecordCreation(mesh, source);
            }

            // Destroyed without the hook, e.g. with their scene.
            _canvasMeshes.RemoveWhere(mesh => mesh == null);
            foreach (var mesh in _recordedData.Keys.Where(mesh => mesh == null).ToList())
            {
                _recordedData.Remove(mesh);
                _dataTimes.Remove(mesh);
                _changedSinceWhole.Remove(mesh);
            }

            // Those changed in the frame are read again, whole, as those already read whole in it.
            foreach (var (mesh, data) in _recordedData)
            {
                if (_changedMeshes.Contains(mesh) || _wholeRecorded.Contains(mesh))
                    continue;

                if (_changedSinceWhole.Remove(mesh))
                {
                    _updateSamples.Add(data);
                    _wholeRecorded.Add(mesh);
                }
                else
                    _dataReferences.Add(new AssetDataReference
                        { Asset = GetAssetIdentifierPayload(mesh), Time = _dataTimes[mesh] });
            }
        }

        protected override void AfterCollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            base.AfterCollectFrameData(frameInfo, ctx);
            _keyframe = false;
            ClearSamples();
        }

        private void ClearSamples()
        {
            _createSamples.Clear();
            _destroySamples.Clear();
            _updateSamples.Clear();
            _dataReferences.Clear();
        }

        private MeshUpdate ReadMesh(Mesh mesh)
        {
            var sample = new MeshUpdate { Mesh = GetAssetIdentifierPayload(mesh), Bounds = mesh.bounds.ToPayload() };

            using var meshData = Mesh.AcquireReadOnlyMeshData(mesh);
            var data = meshData[0];
            var vertexCount = data.vertexCount;

            using (var vertices = new NativeArray<Vector3>(vertexCount, Allocator.Temp))
            {
                data.GetVertices(vertices);
                AddAll(sample.Vertices, vertices.Reinterpret<float>(12));
            }

            if (data.HasVertexAttribute(VertexAttribute.Normal))
            {
                using var normals = new NativeArray<Vector3>(vertexCount, Allocator.Temp);
                data.GetNormals(normals);
                AddAll(sample.Normals, normals.Reinterpret<float>(12));
            }

            if (data.HasVertexAttribute(VertexAttribute.Tangent))
            {
                using var tangents = new NativeArray<Vector4>(vertexCount, Allocator.Temp);
                data.GetTangents(tangents);
                AddAll(sample.Tangents, tangents.Reinterpret<float>(16));
            }

            if (data.HasVertexAttribute(VertexAttribute.Color))
            {
                using var colors = new NativeArray<Color>(vertexCount, Allocator.Temp);
                data.GetColors(colors);
                AddAll(sample.Colors, colors.Reinterpret<float>(16));
            }

            for (var channel = 0; channel < UVChannelCount; channel++)
            {
                var attribute = VertexAttribute.TexCoord0 + channel;
                if (!data.HasVertexAttribute(attribute))
                    continue;

                var uvs = new MeshUpdate.Types.UVChannel
                    { Channel = channel, Dimension = data.GetVertexAttributeDimension(attribute) };
                using var values = new NativeArray<float>(vertexCount * uvs.Dimension, Allocator.Temp);
                switch (uvs.Dimension)
                {
                    case 2:
                        data.GetUVs(channel, values.Reinterpret<Vector2>(4));
                        break;
                    case 3:
                        data.GetUVs(channel, values.Reinterpret<Vector3>(4));
                        break;
                    default:
                        data.GetUVs(channel, values.Reinterpret<Vector4>(4));
                        break;
                }

                AddAll(uvs.Values, values);
                sample.Uvs.Add(uvs);
            }

            for (var subMesh = 0; subMesh < data.subMeshCount; subMesh++)
            {
                var descriptor = data.GetSubMesh(subMesh);
                using var indices = new NativeArray<int>(descriptor.indexCount, Allocator.Temp);
                data.GetIndices(indices, subMesh);
                var subMeshSample = new MeshUpdate.Types.SubMesh { Topology = (int)descriptor.topology };
                AddAll(subMeshSample.Indices, indices.Reinterpret<uint>());
                sample.SubMeshes.Add(subMeshSample);
            }

            // Owned by the mesh: not disposed.
            var bonesPerVertex = mesh.GetBonesPerVertex();
            if (bonesPerVertex.Length > 0)
            {
                // Split from managed copies: indexing native arrays one by one is slow.
                var counts = Buffer<byte>(bonesPerVertex.Length);
                NativeArray<byte>.Copy(bonesPerVertex, counts.Values, counts.Count);
                var allWeights = mesh.GetAllBoneWeights();
                var weights = Buffer<BoneWeight1>(allWeights.Length);
                NativeArray<BoneWeight1>.Copy(allWeights, weights.Values, weights.Count);

                var countValues = Buffer<uint>(counts.Count);
                for (var i = 0; i < counts.Count; i++)
                    countValues.Values[i] = counts.Values[i];
                sample.BonesPerVertex.AddRange(countValues);

                var boneIndices = Buffer<uint>(weights.Count);
                var boneWeights = Buffer<float>(weights.Count);
                for (var i = 0; i < weights.Count; i++)
                {
                    boneIndices.Values[i] = (uint)weights.Values[i].boneIndex;
                    boneWeights.Values[i] = weights.Values[i].weight;
                }

                sample.BoneIndices.AddRange(boneIndices);
                sample.BoneWeights.AddRange(boneWeights);
            }

            mesh.GetBindposes(_bindPoses);
            foreach (var bindPose in _bindPoses)
            {
                for (var i = 0; i < 16; i++)
                    sample.BindPoses.Add(bindPose[i]);
            }

            for (var shape = 0; shape < mesh.blendShapeCount; shape++)
                sample.BlendShapes.Add(ReadBlendShape(mesh, shape));

            return sample;
        }

        // Only the vertices each frame moves: blend shapes usually move a small part of the mesh.
        private MeshUpdate.Types.BlendShape ReadBlendShape(Mesh mesh, int shape)
        {
            if (_deltaVertices.Length != mesh.vertexCount)
            {
                _deltaVertices = new Vector3[mesh.vertexCount];
                _deltaNormals = new Vector3[mesh.vertexCount];
                _deltaTangents = new Vector3[mesh.vertexCount];
            }

            var sample = new MeshUpdate.Types.BlendShape { Name = mesh.GetBlendShapeName(shape) };
            for (var frame = 0; frame < mesh.GetBlendShapeFrameCount(shape); frame++)
            {
                mesh.GetBlendShapeFrameVertices(shape, frame, _deltaVertices, _deltaNormals, _deltaTangents);
                var frameSample = new MeshUpdate.Types.BlendShape.Types.Frame
                    { Weight = mesh.GetBlendShapeFrameWeight(shape, frame) };

                // Compared as integers, at once for the three deltas: much faster than vector by vector. A -0 delta
                // counts as a move.
                var vertices = MemoryMarshal.Cast<Vector3, int>(_deltaVertices);
                var normals = MemoryMarshal.Cast<Vector3, int>(_deltaNormals);
                var tangents = MemoryMarshal.Cast<Vector3, int>(_deltaTangents);
                _moved.Clear();
                for (var vertex = 0; vertex < _deltaVertices.Length; vertex++)
                {
                    var i = 3 * vertex;
                    if ((vertices[i] | vertices[i + 1] | vertices[i + 2] | normals[i] | normals[i + 1] | normals[i + 2] |
                         tangents[i] | tangents[i + 1] | tangents[i + 2]) != 0)
                        _moved.Add((uint)vertex);
                }

                frameSample.Indices.AddRange(_moved);
                AddDeltas(frameSample.DeltaVertices, _deltaVertices, _moved);
                AddDeltas(frameSample.DeltaNormals, _deltaNormals, _moved);
                AddDeltas(frameSample.DeltaTangents, _deltaTangents, _moved);
                sample.Frames.Add(frameSample);
            }

            return sample;
        }

        // The deltas of the moved vertices, none if they are all zero.
        private void AddDeltas(RepeatedField<float> values, Vector3[] deltas, List<uint> moved)
        {
            var buffer = Buffer<float>(moved.Count * 3);
            var nonZero = false;
            for (var i = 0; i < moved.Count; i++)
            {
                var delta = deltas[moved[i]];
                buffer.Values[3 * i] = delta.x;
                buffer.Values[3 * i + 1] = delta.y;
                buffer.Values[3 * i + 2] = delta.z;
                nonZero |= delta.x != 0 || delta.y != 0 || delta.z != 0;
            }

            if (nonZero)
                values.AddRange(buffer);
        }

        // Copied in one go rather than value by value: a mesh can have 100k+ vertices.
        private void AddAll<T>(RepeatedField<T> values, NativeArray<T> source) where T : struct
        {
            var buffer = Buffer<T>(source.Length);
            NativeArray<T>.Copy(source, buffer.Values, buffer.Count);
            values.AddRange(buffer);
        }

        // Its content is overwritten by the next use of the type.
        private ReusedBuffer<T> Buffer<T>(int count)
        {
            if (!_buffers.TryGetValue(typeof(T), out var buffer))
                _buffers[typeof(T)] = buffer = new ReusedBuffer<T>();

            var reused = (ReusedBuffer<T>)buffer;
            reused.Resize(count);
            return reused;
        }

        /// <summary>
        /// The first <see cref="Count"/> values of an array reused whatever the number of values, which
        /// <see cref="RepeatedField{T}.AddRange"/> copies at once, as a collection, rather than value by value.
        /// </summary>
        private sealed class ReusedBuffer<T> : ICollection, IEnumerable<T>
        {
            public T[] Values = Array.Empty<T>();
            public int Count { get; private set; }

            public void Resize(int count)
            {
                if (Values.Length < count)
                    Values = new T[Math.Max(count, 2 * Values.Length)];
                Count = count;
            }

            public void CopyTo(Array array, int index) => Array.Copy(Values, 0, array, index, Count);

            public bool IsSynchronized => false;

            public object SyncRoot => this;

            public IEnumerator<T> GetEnumerator()
            {
                for (var i = 0; i < Count; i++)
                    yield return Values[i];
            }

            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        }
    }
}
