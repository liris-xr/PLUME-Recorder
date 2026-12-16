using System.Collections.Generic;
using PLUME.Core.Recorder;
using PLUME.Sample.Unity;
using UnityEngine;
using UnityEngine.Rendering;
using static PLUME.Core.Utils.SampleUtils;

namespace PLUME.Base.Module.Unity.Materials
{
    /// <summary>The properties of a shader, by index.</summary>
    internal sealed class ShaderLayout
    {
        public int[] NameIds;
        public string[] Names;
        public ShaderPropertyType[] Types;
        public readonly Dictionary<int, int> Indices = new();
    }

    /// <summary>
    /// Reads the property block of a renderer. A property block cannot be enumerated: its properties are the given
    /// ones, or else probed from the shader properties of the renderer's materials.
    /// </summary>
    internal sealed class PropertyBlockReader
    {
        private readonly Dictionary<Shader, ShaderLayout> _shaderLayouts = new();
        private readonly List<Material> _materials = new();
        private readonly HashSet<int> _blockPropertyIds = new();
        private readonly MaterialPropertyBlock _block = new();

        /// <summary>The block of the material index, or of every material for -1, as a full snapshot.</summary>
        public RendererPropertyBlockUpdate Read(UnityEngine.Renderer renderer, int index, HashSet<int> nameIds,
            RecorderContext ctx)
        {
            if (index < 0)
                renderer.GetPropertyBlock(_block);
            else
                renderer.GetPropertyBlock(_block, index);

            var sample = new RendererPropertyBlockUpdate
            {
                Component = ctx.GetComponentIdentifierPayload(renderer),
                MaterialIndex = index
            };

            if (_block.isEmpty)
                return sample;

            renderer.GetSharedMaterials(_materials);
            _blockPropertyIds.Clear();

            for (var i = 0; i < _materials.Count; i++)
            {
                if ((index < 0 || i == index) && _materials[i] != null)
                    AddBlockProperties(sample.Properties, GetShaderLayout(_materials[i].shader), nameIds, ctx);
            }

            return sample;
        }

        /// <summary>
        /// A hash of the block applying to every material, 0 when empty, allocation-free: tells whether the block
        /// changed without reading it.
        /// </summary>
        public int ReadHash(UnityEngine.Renderer renderer)
        {
            renderer.GetPropertyBlock(_block);
            if (_block.isEmpty)
                return 0;

            renderer.GetSharedMaterials(_materials);
            var hash = 17;
            foreach (var material in _materials)
            {
                if (material == null)
                    continue;

                var layout = GetShaderLayout(material.shader);
                for (var i = 0; i < layout.NameIds.Length; i++)
                    hash = hash * 31 + HashBlockProperty(layout, i);
            }

            return hash;
        }

        private int HashBlockProperty(ShaderLayout layout, int i)
        {
            var nameId = layout.NameIds[i];
            return layout.Types[i] switch
            {
                ShaderPropertyType.Color when _block.HasColor(nameId) => _block.GetColor(nameId).GetHashCode(),
                ShaderPropertyType.Vector when _block.HasVector(nameId) => _block.GetVector(nameId).GetHashCode(),
                ShaderPropertyType.Float or ShaderPropertyType.Range when _block.HasFloat(nameId) =>
                    _block.GetFloat(nameId).GetHashCode(),
                ShaderPropertyType.Int when _block.HasInt(nameId) => _block.GetInt(nameId),
                ShaderPropertyType.Texture when _block.HasTexture(nameId) =>
                    _block.GetTexture(nameId) is { } texture ? texture.GetInstanceID() : 1,
                _ => 0
            };
        }

        // Shaders can be unloaded between recordings.
        public void Clear() => _shaderLayouts.Clear();

        public ShaderLayout GetShaderLayout(Shader shader)
        {
            if (_shaderLayouts.TryGetValue(shader, out var layout))
                return layout;

            var count = shader.GetPropertyCount();
            layout = new ShaderLayout
            {
                NameIds = new int[count],
                Names = new string[count],
                Types = new ShaderPropertyType[count]
            };

            for (var i = 0; i < count; i++)
            {
                layout.NameIds[i] = shader.GetPropertyNameId(i);
                layout.Names[i] = shader.GetPropertyName(i);
                layout.Types[i] = shader.GetPropertyType(i);
                layout.Indices[layout.NameIds[i]] = i;
            }

            _shaderLayouts[shader] = layout;
            return layout;
        }

        private void AddBlockProperties(ICollection<MaterialProperty> properties, ShaderLayout layout,
            HashSet<int> nameIds, RecorderContext ctx)
        {
            if (nameIds == null)
            {
                for (var i = 0; i < layout.NameIds.Length; i++)
                    AddBlockProperty(properties, layout, i, ctx);
                return;
            }

            foreach (var nameId in nameIds)
            {
                if (layout.Indices.TryGetValue(nameId, out var index))
                    AddBlockProperty(properties, layout, index, ctx);
            }
        }

        private void AddBlockProperty(ICollection<MaterialProperty> properties, ShaderLayout layout, int i,
            RecorderContext ctx)
        {
            var nameId = layout.NameIds[i];

            if (!_blockPropertyIds.Add(nameId))
                return;

            var name = layout.Names[i];

            switch (layout.Types[i])
            {
                case ShaderPropertyType.Color when _block.HasColor(nameId):
                    properties.Add(new MaterialProperty
                        { Name = name, ColorValue = _block.GetColor(nameId).ToPayload() });
                    break;
                case ShaderPropertyType.Vector when _block.HasVector(nameId):
                    properties.Add(new MaterialProperty
                        { Name = name, VectorValue = _block.GetVector(nameId).ToPayload() });
                    break;
                case ShaderPropertyType.Float or ShaderPropertyType.Range when _block.HasFloat(nameId):
                    properties.Add(new MaterialProperty { Name = name, FloatValue = _block.GetFloat(nameId) });
                    break;
                case ShaderPropertyType.Int when _block.HasInt(nameId):
                    properties.Add(new MaterialProperty { Name = name, IntValue = _block.GetInt(nameId) });
                    break;
                case ShaderPropertyType.Texture when _block.HasTexture(nameId):
                    properties.Add(new MaterialProperty
                        { Name = name, TextureValue = ctx.GetAssetIdentifierPayload(_block.GetTexture(nameId)) });
                    break;
            }
        }
    }
}
