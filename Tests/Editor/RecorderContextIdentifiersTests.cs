using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Google.Protobuf.WellKnownTypes;
using NUnit.Framework;
using PLUME.Base.Module.Unity.Materials;
using PLUME.Base.Module.Unity.MeshFilter;
using PLUME.Core.Object.SafeRef;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Core.Settings;
using PLUME.Sample;
using PLUME.Sample.Unity;
using Unity.Collections;
using UnityEngine;
using Object = UnityEngine.Object;
using RecordMetadata = PLUME.Core.Recorder.RecordMetadata;

namespace Tests.Editor
{
    /// <summary>
    /// The identifiers samples refer to objects by belong to the recorder context and its record, which declares each
    /// object once and gives the assets not in the bundle to the modules recording them.
    /// </summary>
    [TestFixture]
    public class RecorderContextIdentifiersTests
    {
        private readonly List<(RecorderContext Ctx, Record Record)> _recordings = new();
        private readonly List<Object> _objects = new();

        [TearDown]
        public void TearDown()
        {
            foreach (var (ctx, record) in _recordings)
            {
                foreach (var module in ctx.Modules)
                {
                    module.StopRecording(ctx);
                    module.Destroy(ctx);
                }

                ctx.Status = RecorderStatus.Stopped;
                record.Dispose();
            }

            _recordings.Clear();
            foreach (var obj in _objects)
                Object.DestroyImmediate(obj);
            _objects.Clear();
        }

        [Test]
        public void SameObject_IsDeclaredOnce_WithOneIdentifier()
        {
            var ctx = StartRecording();
            var go = Track(new GameObject("identified"));
            var safeRef = ctx.SafeRefProvider.GetOrCreateComponentSafeRef(go.transform);

            var id = ctx.GetComponentIdentifierPayload(go.transform).Id;

            Assert.That(id, Is.Not.Zero);
            Assert.That(ctx.GetComponentIdentifierPayload(go.transform).Id, Is.EqualTo(id));
            Assert.That(ctx.GetComponentIdentifierPayload(safeRef).Id, Is.EqualTo(id),
                "The component and its safe ref should have one identifier.");
            Assert.That(ctx.GetGameObjectIdentifierPayload(go).Id,
                Is.EqualTo(ctx.GetGameObjectIdentifierPayload(safeRef.GameObjectSafeRef).Id));
            Assert.That(Declarations(ctx.CurrentRecord).Select(TypeName),
                Is.EqualTo(new[] { nameof(GameObjectDeclaration), nameof(ComponentDeclaration) }));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void UnbundledAssets_AreDeclaredOnce_AndCreatedByTheirModule_WhateverTheModuleOrder(bool materialFirst)
        {
            var meshModule = new MeshRecorderModule();
            var materialModule = new MaterialRecorderModule();
            var ctx = materialFirst
                ? StartRecording(materialModule, meshModule)
                : StartRecording(meshModule, materialModule);
            var mesh = Track(Triangle());
            var material = Track(new Material(Shader.Find("Hidden/InternalErrorShader")));

            var meshId = ctx.GetAssetIdentifierPayload(mesh).Id;
            var materialId = ctx.GetAssetIdentifierPayload(material).Id;
            Assert.That(ctx.GetAssetIdentifierPayload(mesh).Id, Is.EqualTo(meshId));
            Assert.That(ctx.GetAssetIdentifierPayload(material).Id, Is.EqualTo(materialId));

            var meshFrame = CollectFrame(meshModule, ctx);
            var materialFrame = CollectFrame(materialModule, ctx);
            Assert.That(Unpack<MeshCreate>(meshFrame).Select(create => create.Mesh.Id), Is.EqualTo(new[] { meshId }));
            Assert.That(Unpack<MaterialCreate>(materialFrame).Select(create => create.Material.Id),
                Has.Exactly(1).EqualTo(materialId));
            Assert.That(Unpack<MaterialCreate>(materialFrame).Select(create => create.Material.Id),
                Has.None.EqualTo(meshId), "The material module should only create materials.");
            var declaredIds = Unpack<AssetDeclaration>(Declarations(ctx.CurrentRecord)).Select(asset => asset.Id)
                .ToList();
            Assert.That(declaredIds, Has.Exactly(1).EqualTo(meshId));
            Assert.That(declaredIds, Has.Exactly(1).EqualTo(materialId));
        }

        [Test]
        public void TwoContexts_ShareNoIdentity()
        {
            var meshModuleA = new MeshRecorderModule();
            var meshModuleB = new MeshRecorderModule();
            var a = StartRecording(meshModuleA);
            var b = StartRecording(meshModuleB);
            var go = Track(new GameObject("recorded twice"));
            var mesh = Track(Triangle());

            Assert.That(a.GetGameObjectIdentifierPayload(go).Id, Is.EqualTo(1));
            var meshId = a.GetAssetIdentifierPayload(mesh).Id;
            Assert.That(b.GetGameObjectIdentifierPayload(go).Id, Is.EqualTo(1), "Each record numbers its own objects.");

            Assert.That(Unpack<MeshCreate>(CollectFrame(meshModuleA, a)).Select(create => create.Mesh.Id),
                Is.EqualTo(new[] { meshId }));
            Assert.That(Unpack<MeshCreate>(CollectFrame(meshModuleB, b)), Is.Empty,
                "The mesh declared by the other context should not be recorded.");
            Assert.That(Declarations(b.CurrentRecord).Select(TypeName),
                Is.EqualTo(new[] { nameof(GameObjectDeclaration) }));
        }

        private RecorderContext StartRecording(params IRecorderModule[] modules)
        {
            var ctx = new RecorderContext(Array.AsReadOnly(modules), new SafeRefProvider(), new InMemorySettingsProvider());
            var record = new Record(new Clock(), new RecordMetadata("identifiers", "", DateTime.UtcNow),
                Allocator.Persistent);
            _recordings.Add((ctx, record));

            foreach (var module in modules)
                module.Create(ctx);
            ctx.CurrentRecord = record;
            foreach (var module in modules)
                module.StartRecording(ctx);
            ctx.Status = RecorderStatus.Recording;
            return ctx;
        }

        // The mesh module reads the vertex positions of the meshes it records.
        private static Mesh Triangle() => new()
            { vertices = new[] { Vector3.zero, Vector3.right, Vector3.up }, triangles = new[] { 0, 1, 2 } };

        private T Track<T>(T obj) where T : Object
        {
            _objects.Add(obj);
            return obj;
        }

        // The samples of a frame of the module, as the recorder writes them.
        private static List<Any> CollectFrame(IFrameDataRecorderModule module, RecorderContext ctx)
        {
            var frameInfo = new FrameInfo(0, 0);
            module.BeforeEnqueueFrameData(frameInfo, ctx);
            module.EnqueueFrameData(frameInfo, ctx);
            module.AfterEnqueueFrameData(frameInfo, ctx);
            using var writer = new FrameDataWriter(Allocator.Temp);
            module.SerializeFrameData(frameInfo, writer);
            using var output = new NativeList<byte>(Allocator.Temp);
            writer.CopyTo(output);
            return PLUME.Sample.Unity.Frame.Parser.ParseFrom(output.AsArray().ToArray()).Data.ToList();
        }

        private static IEnumerable<T> Unpack<T>(IEnumerable<Any> samples) where T : Google.Protobuf.IMessage, new()
        {
            var descriptor = new T().Descriptor;
            return samples.Where(sample => sample.Is(descriptor)).Select(sample => sample.Unpack<T>()).ToList();
        }

        private static string TypeName(Any sample) => sample.TypeUrl[(sample.TypeUrl.LastIndexOf('.') + 1)..];

        // The declarations recorded so far, in order.
        private static List<Any> Declarations(Record record)
        {
            using var declarations = new DataChunks(Allocator.Temp);
            using var timeless = new DataChunks(Allocator.Temp);
            using var timestamped = new DataChunksTimestamped(Allocator.Temp);
            record.RemoveSamplesToWrite(declarations, timeless, timestamped, null);

            using var stream = new MemoryStream(declarations.GetDataSpan().ToArray());
            var samples = new List<Any>();
            while (stream.Position < stream.Length)
                samples.Add(PackedSample.Parser.ParseDelimitedFrom(stream).Payload);
            return samples;
        }
    }
}
