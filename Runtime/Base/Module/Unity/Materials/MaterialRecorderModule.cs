using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using PLUME.Base.Hooks;
using PLUME.Base.Module.Unity.Common;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Sample.Unity;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Scripting;
using static PLUME.Core.Utils.SampleUtils;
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
    public class MaterialRecorderModule : UnbundledAssetRecorderModule<Material, Object, MaterialCreate,
        MaterialDestroy, MaterialUpdate, RendererPropertyBlockUpdate>
    {
        private sealed class PendingChanges : PropertyChanges
        {
            public readonly Dictionary<string, bool> Keywords = new();

            public override void Clear()
            {
                base.Clear();
                Keywords.Clear();
            }
        }

        private readonly List<(Material, Object)> _pendingCreations = new();
        private readonly PropertyChangeTracker<Material, PendingChanges> _materialProperties = new();
        // Properties of each renderer block, all when unknown (block filled outside the hooks).
        private readonly PropertyChangeTracker<(UnityEngine.Renderer, int), PropertyChanges> _rendererBlocks = new();
        private readonly ConditionalWeakTable<MaterialPropertyBlock, HashSet<int>> _blockProperties = new();
        private readonly PropertyBlockReader _propertyBlocks = new();

        protected override void OnCreate(RecorderContext ctx)
        {
            base.OnCreate(ctx);

            Subscribe<MaterialHooks.OnCreatedDelegate>(
                h => MaterialHooks.OnCreated += h, h => MaterialHooks.OnCreated -= h,
                (material, source) => OnMaterialCreated(material, source, ctx));
            Subscribe<MaterialHooks.OnPropertyChangedDelegate>(
                h => MaterialHooks.OnPropertyChanged += h, h => MaterialHooks.OnPropertyChanged -= h,
                (material, nameId) => OnPropertyChanged(material, nameId, ctx));
            Subscribe<MaterialHooks.OnKeywordChangedDelegate>(
                h => MaterialHooks.OnKeywordChanged += h, h => MaterialHooks.OnKeywordChanged -= h,
                (material, keyword, enabled) => OnKeywordChanged(material, keyword, enabled, ctx));
            Subscribe<MaterialHooks.OnShaderOrRenderQueueChangedDelegate>(
                h => MaterialHooks.OnShaderOrRenderQueueChanged += h,
                h => MaterialHooks.OnShaderOrRenderQueueChanged -= h,
                material => OnAllPropertiesChanged(material, ctx));
            Subscribe<MaterialHooks.OnAllPropertiesChangedDelegate>(
                h => MaterialHooks.OnAllPropertiesChanged += h, h => MaterialHooks.OnAllPropertiesChanged -= h,
                material => OnAllPropertiesChanged(material, ctx));
            Subscribe<ObjectHooks.OnInstantiatedDelegate>(
                h => ObjectHooks.OnInstantiated += h, h => ObjectHooks.OnInstantiated -= h,
                (original, instance) => OnInstantiated(original, instance, ctx));
            Subscribe<System.Action<UnityEngine.Object>>(
                h => UnbundledAssetDeclared += h, h => UnbundledAssetDeclared -= h,
                asset =>
                {
                    // Created at once, whatever its hide flags since the record uses it: a copy's source, declared by
                    // the copy's creation, is then created before the copy.
                    if (asset is Material material && ctx.IsRecordingWith(this) && !IsRuntimeAsset(material))
                        RecordCreation(material, _pendingCreations.Find(creation => creation.Item1 == material).Item2);
                });
            Subscribe<RendererHooks.OnPropertyBlockChangedDelegate>(
                h => RendererHooks.OnPropertyBlockChanged += h, h => RendererHooks.OnPropertyBlockChanged -= h,
                (renderer, block) => OnPropertyBlockChanged(renderer, block, -1, ctx));
            Subscribe<RendererHooks.OnPropertyBlockMaterialIndexChangedDelegate>(
                h => RendererHooks.OnPropertyBlockMaterialIndexChanged += h,
                h => RendererHooks.OnPropertyBlockMaterialIndexChanged -= h,
                (renderer, block, index) => OnPropertyBlockChanged(renderer, block, index, ctx));
            Subscribe<MaterialPropertyBlockHooks.OnPropertySetDelegate>(
                h => MaterialPropertyBlockHooks.OnPropertySet += h, h => MaterialPropertyBlockHooks.OnPropertySet -= h,
                (block, nameId) => _blockProperties.GetValue(block, _ => new HashSet<int>()).Add(nameId));
            Subscribe<MaterialPropertyBlockHooks.OnClearedDelegate>(
                h => MaterialPropertyBlockHooks.OnCleared += h, h => MaterialPropertyBlockHooks.OnCleared -= h,
                block =>
                {
                    if (_blockProperties.TryGetValue(block, out var nameIds))
                        nameIds.Clear();
                });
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
            _pendingCreations.Clear();
            _materialProperties.Clear();
            _rendererBlocks.Clear();
            _propertyBlocks.Clear();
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
            if (ctx.IsRecordingWith(this) && !IsEngineAsset(material))
                _materialProperties.MarkChanged(material, nameId);
        }

        private void OnKeywordChanged(Material material, string keyword, bool enabled, RecorderContext ctx)
        {
            if (ctx.IsRecordingWith(this) && !IsEngineAsset(material))
                _materialProperties.GetChanges(material).Keywords[keyword] = enabled;
        }

        // A new shader also changes the properties and keywords the material has.
        private void OnAllPropertiesChanged(Material material, RecorderContext ctx)
        {
            if (ctx.IsRecordingWith(this) && !IsEngineAsset(material))
                _materialProperties.MarkAllChanged(material);
        }

        private void OnPropertyBlockChanged(UnityEngine.Renderer renderer, MaterialPropertyBlock block, int index,
            RecorderContext ctx)
        {
            if (!ctx.IsRecordingWith(this))
                return;

            // Replaces the block set before in the frame. The block can be changed and set on other renderers
            // afterwards: its properties are copied.
            var changes = _rendererBlocks.GetChanges((renderer, index));
            changes.Clear();

            if (block != null && _blockProperties.TryGetValue(block, out var nameIds))
                changes.Properties.UnionWith(nameIds);
            else
                changes.AllProperties = true;
        }

        protected override void OnForget(Material material)
        {
            base.OnForget(material);
            _materialProperties.Remove(material);
        }

        // The runtime materials are created again with their full state, and the blocks recorded again.
        protected override void OnKeyframe(RecorderContext ctx)
        {
            base.OnKeyframe(ctx);

            foreach (var material in RuntimeAssets.Keys)
            {
                CreateSamples.Add(new MaterialCreate
                    { Material = GetAssetIdentifierPayload(material), Shader = GetAssetIdentifierPayload(material.shader) });
                _materialProperties.MarkAllChanged(material);
            }

            // Asset materials changed at runtime too.
            _materialProperties.RequestFullState();
            _rendererBlocks.RequestFullState();
        }

        protected override void CollectSamples(FrameInfo frameInfo, RecorderContext ctx)
        {
            foreach (var (material, source) in _pendingCreations)
            {
                if (material != null && material.hideFlags == HideFlags.None)
                    RecordCreation(material, source);
            }

            _pendingCreations.Clear();

            // Until none is left: recording a material's changes can declare another, created with its changes.
            while (_materialProperties.HasChanges)
            {
                foreach (var (material, pending) in _materialProperties.TakeChanges())
                {
                    try
                    {
                        if (material != null)
                            RecordChanges(material, pending);
                        else
                            _materialProperties.Remove(material);
                    }
                    catch (Exception e)
                    {
                        ModuleFaults.ReportObjectFailure(this, nameof(RecordChanges), e);
                    }
                }
            }

            foreach (var ((renderer, index), changes) in _rendererBlocks.TakeChanges())
            {
                try
                {
                    if (renderer != null)
                        RecordPropertyBlock(renderer, index, changes.AllProperties ? null : changes.Properties);
                    else
                        _rendererBlocks.Remove((renderer, index));
                }
                catch (Exception e)
                {
                    ModuleFaults.ReportObjectFailure(this, nameof(RecordPropertyBlock), e);
                }
            }
        }

        private void RecordCreation(Material material, Object source)
        {
            // Its values may already differ from its source's: recorded with the changes of the frame, played after.
            if (TryAddRuntimeAsset(material, source))
                _materialProperties.MarkAllChanged(material);
        }

        protected override MaterialCreate CreateCreateSample(AssetIdentifier id, Material material, Object source)
        {
            var sample = new MaterialCreate { Material = id };

            if (source is Material sourceMaterial)
                sample.SourceMaterial = GetAssetIdentifierPayload(sourceMaterial);
            else
                sample.Shader = GetAssetIdentifierPayload(source is Shader shader ? shader : material.shader);
            return sample;
        }

        protected override MaterialDestroy CreateDestroySample(AssetIdentifier id) => new() { Material = id };

        private void RecordChanges(Material material, PendingChanges pending)
        {
            var shader = material.shader;
            var layout = _propertyBlocks.GetShaderLayout(shader);
            var sample = default(MaterialUpdate);

            if (pending.AllProperties)
            {
                GetOrCreateUpdate(material, ref sample).Shader = GetAssetIdentifierPayload(shader);
                sample.RenderQueue = material.renderQueue;

                for (var i = 0; i < layout.NameIds.Length; i++)
                    RecordMaterialProperty(material, layout, i, ref sample);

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
                        RecordMaterialProperty(material, layout, index, ref sample);
                }

                foreach (var (keyword, enabled) in pending.Keywords)
                {
                    var update = GetOrCreateUpdate(material, ref sample);
                    (enabled ? update.EnabledKeywords : update.DisabledKeywords).Add(keyword);
                }
            }

            if (sample != null)
                UpdateSamples.Add(sample);
        }

        private static MaterialUpdate GetOrCreateUpdate(Material material, ref MaterialUpdate sample) =>
            sample ??= new MaterialUpdate { Material = GetAssetIdentifierPayload(material) };

        private void RecordMaterialProperty(Material material, ShaderLayout layout, int index,
            ref MaterialUpdate sample)
        {
            var nameId = layout.NameIds[index];
            var value = new PropertyValue();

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
                    value.Object = material.GetTexture(nameId);
                    break;
                default:
                    return;
            }

            if (!_materialProperties.Take(material, nameId, value))
                return;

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
                    properties.Add(new MaterialProperty { Name = name, IntValue = (int)value.Int });
                    break;
                case ShaderPropertyType.Texture:
                    properties.Add(new MaterialProperty
                        { Name = name, TextureValue = GetAssetIdentifierPayload(value.Object) });
                    properties.Add(new MaterialProperty
                        { Name = name, TextureScaleOffsetValue = value.Value.ToPayload() });
                    break;
            }
        }

        // Read once per frame with the block the renderer ended up with.
        private void RecordPropertyBlock(UnityEngine.Renderer renderer, int index, HashSet<int> nameIds) =>
            EventSamples.Add(_propertyBlocks.Read(renderer, index, nameIds));
    }
}
