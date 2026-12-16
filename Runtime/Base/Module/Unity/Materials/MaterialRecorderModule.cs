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

            Subscribe<Material, Object>(
                h => MaterialHooks.OnCreated += h.Invoke, h => MaterialHooks.OnCreated -= h.Invoke,
                (material, source) => OnMaterialCreated(material, source, ctx));
            Subscribe<Material, int>(
                h => MaterialHooks.OnPropertyChanged += h.Invoke, h => MaterialHooks.OnPropertyChanged -= h.Invoke,
                (material, nameId) => OnPropertyChanged(material, nameId, ctx));
            Subscribe<Material, string, bool>(
                h => MaterialHooks.OnKeywordChanged += h.Invoke, h => MaterialHooks.OnKeywordChanged -= h.Invoke,
                (material, keyword, enabled) => OnKeywordChanged(material, keyword, enabled, ctx));
            Subscribe<Material>(
                h => MaterialHooks.OnShaderOrRenderQueueChanged += h.Invoke,
                h => MaterialHooks.OnShaderOrRenderQueueChanged -= h.Invoke,
                material => OnAllPropertiesChanged(material, ctx));
            Subscribe<Material>(
                h => MaterialHooks.OnAllPropertiesChanged += h.Invoke,
                h => MaterialHooks.OnAllPropertiesChanged -= h.Invoke,
                material => OnAllPropertiesChanged(material, ctx));
            Subscribe<Object, Object>(
                h => ObjectHooks.OnInstantiated += h.Invoke, h => ObjectHooks.OnInstantiated -= h.Invoke,
                (original, instance) => OnInstantiated(original, instance, ctx));
            Subscribe<UnityEngine.Renderer, MaterialPropertyBlock>(
                h => RendererHooks.OnPropertyBlockChanged += h.Invoke,
                h => RendererHooks.OnPropertyBlockChanged -= h.Invoke,
                (renderer, block) => OnPropertyBlockChanged(renderer, block, -1, ctx));
            Subscribe<UnityEngine.Renderer, MaterialPropertyBlock, int>(
                h => RendererHooks.OnPropertyBlockMaterialIndexChanged += h.Invoke,
                h => RendererHooks.OnPropertyBlockMaterialIndexChanged -= h.Invoke,
                (renderer, block, index) => OnPropertyBlockChanged(renderer, block, index, ctx));

            // Tracked even when not recording: a block filled before the recording can be set on renderers during it.
            Subscribe<MaterialPropertyBlock, int>(
                h => MaterialPropertyBlockHooks.OnPropertySet += h.Invoke,
                h => MaterialPropertyBlockHooks.OnPropertySet -= h.Invoke,
                (block, nameId) => _blockProperties.GetValue(block, _ => new HashSet<int>()).Add(nameId),
                whileNotRecording: true);
            Subscribe<MaterialPropertyBlock>(
                h => MaterialPropertyBlockHooks.OnCleared += h.Invoke,
                h => MaterialPropertyBlockHooks.OnCleared -= h.Invoke,
                block =>
                {
                    if (_blockProperties.TryGetValue(block, out var nameIds))
                        nameIds.Clear();
                }, whileNotRecording: true);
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
            _pendingCreations.Add((material, source));
        }

        private void OnInstantiated(Object original, Object instance, RecorderContext ctx)
        {
            if (instance is Material material)
                _pendingCreations.Add((material, original));
        }

        private void OnPropertyChanged(Material material, int nameId, RecorderContext ctx)
        {
            if (!IsEngineAsset(material))
                _materialProperties.MarkChanged(material, nameId);
        }

        private void OnKeywordChanged(Material material, string keyword, bool enabled, RecorderContext ctx)
        {
            if (!IsEngineAsset(material))
                _materialProperties.GetChanges(material).Keywords[keyword] = enabled;
        }

        // A new shader also changes the properties and keywords the material has.
        private void OnAllPropertiesChanged(Material material, RecorderContext ctx)
        {
            if (!IsEngineAsset(material))
                _materialProperties.MarkAllChanged(material);
        }

        private void OnPropertyBlockChanged(UnityEngine.Renderer renderer, MaterialPropertyBlock block, int index,
            RecorderContext ctx)
        {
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
                    { Material = ctx.GetAssetIdentifierPayload(material), Shader = ctx.GetAssetIdentifierPayload(material.shader) });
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
                    RecordCreation(material, source, ctx);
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
                            RecordChanges(material, pending, ctx);
                        else
                            _materialProperties.Remove(material);
                    }
                    catch (Exception e)
                    {
                        ModuleFaults.ReportObjectFailure(this, nameof(RecordChanges), e, material);
                    }
                }
            }

            foreach (var ((renderer, index), changes) in _rendererBlocks.TakeChanges())
            {
                try
                {
                    if (renderer != null)
                        RecordPropertyBlock(renderer, index, changes.AllProperties ? null : changes.Properties, ctx);
                    else
                        _rendererBlocks.Remove((renderer, index));
                }
                catch (Exception e)
                {
                    ModuleFaults.ReportObjectFailure(this, nameof(RecordPropertyBlock), e, renderer);
                }
            }
        }

        // Created at once, whatever its hide flags since the record uses it: a copy's source, declared by the copy's
        // creation, is then created before the copy.
        protected override void OnUnbundledAssetDeclared(Material material, RecorderContext ctx)
        {
            if (!IsRuntimeAsset(material))
                RecordCreation(material, _pendingCreations.Find(creation => creation.Item1 == material).Item2, ctx);
        }

        private void RecordCreation(Material material, Object source, RecorderContext ctx)
        {
            // Its values may already differ from its source's: recorded with the changes of the frame, played after.
            if (TryAddRuntimeAsset(material, source, ctx))
                _materialProperties.MarkAllChanged(material);
        }

        protected override MaterialCreate CreateCreateSample(AssetIdentifier id, Material material, Object source,
            RecorderContext ctx)
        {
            var sample = new MaterialCreate { Material = id };

            if (source is Material sourceMaterial)
                sample.SourceMaterial = ctx.GetAssetIdentifierPayload(sourceMaterial);
            else
                sample.Shader = ctx.GetAssetIdentifierPayload(source is Shader shader ? shader : material.shader);
            return sample;
        }

        protected override MaterialDestroy CreateDestroySample(AssetIdentifier id) => new() { Material = id };

        private void RecordChanges(Material material, PendingChanges pending, RecorderContext ctx)
        {
            var shader = material.shader;
            var layout = _propertyBlocks.GetShaderLayout(shader);
            var sample = default(MaterialUpdate);

            if (pending.AllProperties)
            {
                GetOrCreateUpdate(material, ref sample, ctx).Shader = ctx.GetAssetIdentifierPayload(shader);
                sample.RenderQueue = material.renderQueue;

                for (var i = 0; i < layout.NameIds.Length; i++)
                    RecordMaterialProperty(material, layout, i, ref sample, ctx);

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
                        RecordMaterialProperty(material, layout, index, ref sample, ctx);
                }

                foreach (var (keyword, enabled) in pending.Keywords)
                {
                    var update = GetOrCreateUpdate(material, ref sample, ctx);
                    (enabled ? update.EnabledKeywords : update.DisabledKeywords).Add(keyword);
                }
            }

            if (sample != null)
                UpdateSamples.Add(sample);
        }

        private static MaterialUpdate GetOrCreateUpdate(Material material, ref MaterialUpdate sample,
            RecorderContext ctx) =>
            sample ??= new MaterialUpdate { Material = ctx.GetAssetIdentifierPayload(material) };

        private void RecordMaterialProperty(Material material, ShaderLayout layout, int index,
            ref MaterialUpdate sample, RecorderContext ctx)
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

            var properties = GetOrCreateUpdate(material, ref sample, ctx).Properties;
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
                        { Name = name, TextureValue = ctx.GetAssetIdentifierPayload(value.Object) });
                    properties.Add(new MaterialProperty
                        { Name = name, TextureScaleOffsetValue = value.Value.ToPayload() });
                    break;
            }
        }

        // Read once per frame with the block the renderer ended up with.
        private void RecordPropertyBlock(UnityEngine.Renderer renderer, int index, HashSet<int> nameIds,
            RecorderContext ctx) =>
            EventSamples.Add(_propertyBlocks.Read(renderer, index, nameIds, ctx));
    }
}
