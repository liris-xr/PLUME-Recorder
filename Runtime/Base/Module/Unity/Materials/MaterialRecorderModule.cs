using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using PLUME.Base.Hooks;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Sample.Unity;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Scripting;
using static PLUME.Core.Utils.SampleUtils;
using MaterialFrameData = PLUME.Base.Module.Unity.Common.ComponentFrameData<PLUME.Sample.Unity.MaterialCreate,
    PLUME.Sample.Unity.MaterialDestroy, PLUME.Sample.Unity.MaterialUpdate,
    PLUME.Sample.Unity.RendererPropertyBlockUpdate>;
using Object = UnityEngine.Object;

namespace PLUME.Base.Module.Unity.Materials
{
    /// <summary>
    /// Records the materials not in the bundle with their state: created at runtime (renderer material instances, new
    /// materials) or embedded in a scene, recorded once the record refers to them. Also records the material property
    /// changes and the renderer property blocks (e.g. XR Interaction Toolkit hover affordances).
    /// <para>
    /// Built for materials animated every frame: hooks only mark what changed, values are read once per recorded
    /// frame, only for the changed properties, and a value equal to the last recorded one is not recorded again.
    /// Engine materials (with hide flags, e.g. created by the render pipeline) are ignored unless the record uses them.
    /// </para>
    /// </summary>
    [Preserve]
    public class MaterialRecorderModule : FrameDataRecorderModule<MaterialFrameData>, IUnbundledAssetRecorderModule
    {
        private class PendingChanges
        {
            public bool AllProperties;
            public readonly HashSet<int> Properties = new();
            public readonly Dictionary<string, bool> Keywords = new();

            public void Clear()
            {
                AllProperties = false;
                Properties.Clear();
                Keywords.Clear();
            }
        }

        private struct RecordedValue
        {
            public Vector4 Value;
            public int Int;
            public Texture Texture;
        }

        // The identifier of each runtime material, which a destroyed material no longer gives.
        private readonly Dictionary<Material, AssetIdentifier> _runtimeMaterials = new();
        private readonly List<Material> _destroyedWithoutHook = new();
        private readonly List<(Material, Object)> _pendingCreations = new();
        private readonly Dictionary<Material, PendingChanges> _pendingChanges = new();
        private readonly List<(Material, PendingChanges)> _changesToRecord = new();
        private readonly Stack<PendingChanges> _freePendingChanges = new();
        // Properties of each pending renderer block, null when unknown (block filled outside the hooks).
        private readonly Dictionary<(UnityEngine.Renderer, int), HashSet<int>> _pendingPropertyBlocks = new();
        private readonly Stack<HashSet<int>> _freePropertySets = new();
        private readonly ConditionalWeakTable<MaterialPropertyBlock, HashSet<int>> _blockProperties = new();
        // Blocks recorded on renderers, recorded again at keyframes.
        private readonly HashSet<(UnityEngine.Renderer, int)> _recordedBlocks = new();
        private readonly Dictionary<Material, Dictionary<int, RecordedValue>> _recordedValues = new();
        private readonly PropertyBlockReader _propertyBlocks = new();

        private readonly List<MaterialCreate> _createSamples = new();
        private readonly List<MaterialDestroy> _destroySamples = new();
        private readonly List<MaterialUpdate> _updateSamples = new();
        private readonly List<RendererPropertyBlockUpdate> _propertyBlockSamples = new();

        protected override void OnCreate(RecorderContext ctx)
        {
            base.OnCreate(ctx);

            MaterialHooks.OnCreated += (material, source) => OnMaterialCreated(material, source, ctx);
            MaterialHooks.OnPropertyChanged += (material, nameId) => OnPropertyChanged(material, nameId, ctx);
            MaterialHooks.OnKeywordChanged += (material, keyword, enabled) =>
                OnKeywordChanged(material, keyword, enabled, ctx);
            MaterialHooks.OnShaderOrRenderQueueChanged += material => OnAllPropertiesChanged(material, ctx);
            MaterialHooks.OnAllPropertiesChanged += material => OnAllPropertiesChanged(material, ctx);
            ObjectHooks.OnInstantiated += (original, instance) => OnInstantiated(original, instance, ctx);
            UnbundledAssetDeclared += asset =>
            {
                // Created at once, whatever its hide flags since the record uses it: a copy's source, declared by the
                // copy's creation, is then created before the copy.
                if (asset is Material material && ctx.IsRecordingWith(this) && !_runtimeMaterials.ContainsKey(material))
                    RecordCreation(material, _pendingCreations.Find(creation => creation.Item1 == material).Item2);
            };
            ObjectHooks.OnBeforeDestroyed += (obj, _) => OnBeforeDestroyed(obj, ctx);
            RendererHooks.OnPropertyBlockChanged += (renderer, block) =>
                OnPropertyBlockChanged(renderer, block, -1, ctx);
            RendererHooks.OnPropertyBlockMaterialIndexChanged += (renderer, block, index) =>
                OnPropertyBlockChanged(renderer, block, index, ctx);
            MaterialPropertyBlockHooks.OnPropertySet += (block, nameId) =>
                _blockProperties.GetValue(block, _ => new HashSet<int>()).Add(nameId);
            MaterialPropertyBlockHooks.OnCleared += block =>
            {
                if (_blockProperties.TryGetValue(block, out var nameIds))
                    nameIds.Clear();
            };
        }

        protected override void OnStartRecording(RecorderContext ctx)
        {
            base.OnStartRecording(ctx);

            // Materials created before the recording started. Objects created at runtime have negative instance ids.
            foreach (var material in Resources.FindObjectsOfTypeAll<Material>())
            {
                if (material.GetInstanceID() < 0)
                    _pendingCreations.Add((material, null));
            }
        }

        protected override void OnStopRecording(RecorderContext ctx)
        {
            base.OnStopRecording(ctx);
            _runtimeMaterials.Clear();
            _destroyedWithoutHook.Clear();
            _pendingCreations.Clear();
            _pendingChanges.Clear();
            _pendingPropertyBlocks.Clear();
            _recordedBlocks.Clear();
            _recordedValues.Clear();
            _propertyBlocks.Clear();
            _createSamples.Clear();
            _destroySamples.Clear();
            _updateSamples.Clear();
            _propertyBlockSamples.Clear();
        }

        // Hide flags are set after the creation (e.g. CoreUtils.CreateEngineMaterial): checked when the frame is
        // recorded.
        private void OnMaterialCreated(Material material, Object source, RecorderContext ctx)
        {
            if (ctx.IsRecordingWith(this))
                _pendingCreations.Add((material, source));
        }

        private void OnInstantiated(Object original, Object instance, RecorderContext ctx)
        {
            if (instance is Material material && ctx.IsRecordingWith(this))
                _pendingCreations.Add((material, original));
        }

        private void OnPropertyChanged(Material material, int nameId, RecorderContext ctx)
        {
            if (ctx.IsRecordingWith(this) && !IsEngineMaterial(material))
                GetPendingChanges(material).Properties.Add(nameId);
        }

        private void OnKeywordChanged(Material material, string keyword, bool enabled, RecorderContext ctx)
        {
            if (ctx.IsRecordingWith(this) && !IsEngineMaterial(material))
                GetPendingChanges(material).Keywords[keyword] = enabled;
        }

        // A new shader also changes the properties and keywords the material has.
        private void OnAllPropertiesChanged(Material material, RecorderContext ctx)
        {
            if (ctx.IsRecordingWith(this) && !IsEngineMaterial(material))
                GetPendingChanges(material).AllProperties = true;
        }

        private void OnPropertyBlockChanged(UnityEngine.Renderer renderer, MaterialPropertyBlock block, int index,
            RecorderContext ctx)
        {
            if (!ctx.IsRecordingWith(this))
                return;

            // The block can be changed and set on other renderers afterwards: its properties are copied.
            var key = (renderer, index);
            _pendingPropertyBlocks.TryGetValue(key, out var nameIds);

            if (block != null && _blockProperties.TryGetValue(block, out var blockNameIds))
            {
                nameIds ??= _freePropertySets.Count > 0 ? _freePropertySets.Pop() : new HashSet<int>();
                nameIds.Clear();
                nameIds.UnionWith(blockNameIds);
            }
            else if (nameIds != null)
            {
                ReleasePropertySet(nameIds);
                nameIds = null;
            }

            _pendingPropertyBlocks[key] = nameIds;
        }

        private void ReleasePropertySet(HashSet<int> nameIds)
        {
            nameIds.Clear();
            _freePropertySets.Push(nameIds);
        }

        private void OnBeforeDestroyed(Object obj, RecorderContext ctx)
        {
            if (obj is Material material && ctx.IsRecordingWith(this))
                Forget(material);
        }

        // Recorded destroyed if it is a runtime material.
        private void Forget(Material material)
        {
            _recordedValues.Remove(material);

            if (_pendingChanges.Remove(material, out var pending))
                ReleasePendingChanges(pending);

            if (_runtimeMaterials.Remove(material, out var id))
                _destroySamples.Add(new MaterialDestroy { Material = id });
        }

        // Runtime materials destroyed without the hook (e.g. by the engine or unhooked code) are recorded destroyed in
        // the frame that finds them.
        protected override void BeforeCollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            base.BeforeCollectFrameData(frameInfo, ctx);

            foreach (var material in _runtimeMaterials.Keys)
            {
                if (material == null)
                    _destroyedWithoutHook.Add(material);
            }

            foreach (var material in _destroyedWithoutHook)
                Forget(material);
            _destroyedWithoutHook.Clear();
        }

        // The runtime materials are created again with their full state, and the blocks recorded again.
        protected override void OnKeyframe(RecorderContext ctx)
        {
            base.OnKeyframe(ctx);

            foreach (var material in _runtimeMaterials.Keys)
            {
                _createSamples.Add(new MaterialCreate
                    { Material = GetAssetIdentifierPayload(material), Shader = GetAssetIdentifierPayload(material.shader) });
                GetPendingChanges(material).AllProperties = true;
            }

            // Asset materials changed at runtime too.
            foreach (var material in _recordedValues.Keys)
            {
                if (material != null)
                    GetPendingChanges(material).AllProperties = true;
            }

            _recordedValues.Clear();

            _recordedBlocks.RemoveWhere(block => block.Item1 == null);
            foreach (var block in _recordedBlocks)
                _pendingPropertyBlocks.TryAdd(block, null);
        }

        protected override MaterialFrameData CollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            foreach (var (material, source) in _pendingCreations)
            {
                if (material != null && material.hideFlags == HideFlags.None)
                    RecordCreation(material, source);
            }

            _pendingCreations.Clear();

            // Until none is left: recording a material's changes can declare another, created with its changes.
            while (_pendingChanges.Count > 0)
            {
                _changesToRecord.Clear();
                foreach (var (material, pending) in _pendingChanges)
                    _changesToRecord.Add((material, pending));
                _pendingChanges.Clear();

                foreach (var (material, pending) in _changesToRecord)
                {
                    try
                    {
                        if (material != null)
                            RecordChanges(material, pending);
                    }
                    catch (Exception e)
                    {
                        ModuleFaults.ReportObjectFailure(this, nameof(RecordChanges), e);
                    }

                    ReleasePendingChanges(pending);
                }
            }

            foreach (var ((renderer, index), nameIds) in _pendingPropertyBlocks)
            {
                try
                {
                    if (renderer != null)
                    {
                        RecordPropertyBlock(renderer, index, nameIds);
                        _recordedBlocks.Add((renderer, index));
                    }
                }
                catch (Exception e)
                {
                    ModuleFaults.ReportObjectFailure(this, nameof(RecordPropertyBlock), e);
                }

                if (nameIds != null)
                    ReleasePropertySet(nameIds);
            }

            _pendingPropertyBlocks.Clear();

            var frameData = MaterialFrameData.Pool.Get();
            frameData.AddCreateSamples(_createSamples);
            frameData.AddDestroySamples(_destroySamples);
            frameData.AddUpdateSamples(_updateSamples);
            frameData.AddEventSamples(_propertyBlockSamples);
            return frameData;
        }

        protected override void AfterCollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            base.AfterCollectFrameData(frameInfo, ctx);
            _createSamples.Clear();
            _destroySamples.Clear();
            _updateSamples.Clear();
            _propertyBlockSamples.Clear();
        }

        // Created by the engine (with hide flags, e.g. by the render pipeline) and unused by the record.
        private bool IsEngineMaterial(Material material) =>
            material.hideFlags != HideFlags.None && !_runtimeMaterials.ContainsKey(material);

        private void RecordCreation(Material material, Object source)
        {
            // Added before its creation is recorded, which declares it: its declaration then finds it recorded.
            if (!_runtimeMaterials.TryAdd(material, null))
                return;

            var id = GetAssetIdentifierPayload(material);
            _runtimeMaterials[material] = id;
            var sample = new MaterialCreate { Material = id };

            if (source is Material sourceMaterial)
                sample.SourceMaterial = GetAssetIdentifierPayload(sourceMaterial);
            else
                sample.Shader = GetAssetIdentifierPayload(source is Shader shader ? shader : material.shader);

            _createSamples.Add(sample);

            // Its values may already differ from its source's: recorded with the changes of the frame, played after.
            GetPendingChanges(material).AllProperties = true;
        }

        private void RecordChanges(Material material, PendingChanges pending)
        {
            var shader = material.shader;
            var layout = _propertyBlocks.GetShaderLayout(shader);
            var sample = default(MaterialUpdate);

            if (!_recordedValues.TryGetValue(material, out var recordedValues))
            {
                recordedValues = new Dictionary<int, RecordedValue>();
                _recordedValues[material] = recordedValues;
            }

            if (pending.AllProperties)
            {
                GetOrCreateUpdate(material, ref sample).Shader = GetAssetIdentifierPayload(shader);
                sample.RenderQueue = material.renderQueue;

                for (var i = 0; i < layout.NameIds.Length; i++)
                    RecordMaterialProperty(material, layout, i, recordedValues, ref sample);

                // The keywords the source material or the previous shader enabled are disabled explicitly.
                sample.EnabledKeywords.Add(material.shaderKeywords);
                foreach (var keyword in shader.keywordSpace.keywords)
                {
                    if (!material.IsKeywordEnabled(keyword))
                        sample.DisabledKeywords.Add(keyword.name);
                }
            }
            else
            {
                foreach (var nameId in pending.Properties)
                {
                    if (layout.Indices.TryGetValue(nameId, out var index))
                        RecordMaterialProperty(material, layout, index, recordedValues, ref sample);
                }

                foreach (var (keyword, enabled) in pending.Keywords)
                {
                    var update = GetOrCreateUpdate(material, ref sample);
                    (enabled ? update.EnabledKeywords : update.DisabledKeywords).Add(keyword);
                }
            }

            if (sample != null)
                _updateSamples.Add(sample);
        }

        private static MaterialUpdate GetOrCreateUpdate(Material material, ref MaterialUpdate sample) =>
            sample ??= new MaterialUpdate { Material = GetAssetIdentifierPayload(material) };

        private static void RecordMaterialProperty(Material material, ShaderLayout layout, int index,
            Dictionary<int, RecordedValue> recordedValues, ref MaterialUpdate sample)
        {
            var nameId = layout.NameIds[index];
            var value = new RecordedValue();

            switch (layout.Types[index])
            {
                case ShaderPropertyType.Color:
                    value.Value = material.GetColor(nameId);
                    break;
                case ShaderPropertyType.Vector:
                    value.Value = material.GetVector(nameId);
                    break;
                case ShaderPropertyType.Float:
                case ShaderPropertyType.Range:
                    value.Value.x = material.GetFloat(nameId);
                    break;
                case ShaderPropertyType.Int:
                    value.Int = material.GetInteger(nameId);
                    break;
                case ShaderPropertyType.Texture:
                    var scale = material.GetTextureScale(nameId);
                    var offset = material.GetTextureOffset(nameId);
                    value.Value = new Vector4(scale.x, scale.y, offset.x, offset.y);
                    value.Texture = material.GetTexture(nameId);
                    break;
                default:
                    return;
            }

            if (recordedValues.TryGetValue(nameId, out var recorded) && recorded.Value == value.Value &&
                recorded.Int == value.Int && ReferenceEquals(recorded.Texture, value.Texture))
                return;

            recordedValues[nameId] = value;
            var properties = GetOrCreateUpdate(material, ref sample).Properties;
            var name = layout.Names[index];

            switch (layout.Types[index])
            {
                case ShaderPropertyType.Color:
                    properties.Add(new MaterialProperty { Name = name, ColorValue = ((Color)value.Value).ToPayload() });
                    break;
                case ShaderPropertyType.Vector:
                    properties.Add(new MaterialProperty { Name = name, VectorValue = value.Value.ToPayload() });
                    break;
                case ShaderPropertyType.Float:
                case ShaderPropertyType.Range:
                    properties.Add(new MaterialProperty { Name = name, FloatValue = value.Value.x });
                    break;
                case ShaderPropertyType.Int:
                    properties.Add(new MaterialProperty { Name = name, IntValue = value.Int });
                    break;
                case ShaderPropertyType.Texture:
                    properties.Add(new MaterialProperty
                        { Name = name, TextureValue = GetAssetIdentifierPayload(value.Texture) });
                    properties.Add(new MaterialProperty
                        { Name = name, TextureScaleOffsetValue = value.Value.ToPayload() });
                    break;
            }
        }

        // Read once per frame with the block the renderer ended up with.
        private void RecordPropertyBlock(UnityEngine.Renderer renderer, int index, HashSet<int> nameIds) =>
            _propertyBlockSamples.Add(_propertyBlocks.Read(renderer, index, nameIds));

        private PendingChanges GetPendingChanges(Material material)
        {
            if (_pendingChanges.TryGetValue(material, out var pending))
                return pending;

            pending = _freePendingChanges.Count > 0 ? _freePendingChanges.Pop() : new PendingChanges();
            _pendingChanges[material] = pending;
            return pending;
        }

        private void ReleasePendingChanges(PendingChanges pending)
        {
            pending.Clear();
            _freePendingChanges.Push(pending);
        }
    }
}
