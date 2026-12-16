#if VFX_ENABLED
using System;
using System.Collections.Generic;
using PLUME.Base.Hooks;
using PLUME.Base.Module.Unity.Common;
using PLUME.Core.Object.SafeRef;
using PLUME.Core.Recorder;
using PLUME.Sample.Unity;
using UnityEngine;
using UnityEngine.Scripting;
using UnityEngine.VFX;
using static PLUME.Core.Utils.SampleUtils;

namespace PLUME.Base.Module.Unity.VisualEffects
{
    /// <summary>
    /// Records VFX Graph effects, re-simulated by a player from their asset with the recorded seed, exposed property
    /// values, events and frame time steps. Property values are read once per recorded frame, only for the properties
    /// set since the last one, and a value equal to the last recorded one is not recorded again.
    /// </summary>
    [Preserve]
    public class VisualEffectRecorderModule : PolledComponentRecorderModule<VisualEffect,
        VisualEffectRecorderModule.State, VisualEffectCreate, VisualEffectDestroy, VisualEffectUpdate,
        VisualEffectEvent>
    {
        public struct State
        {
            public VisualEffect Effect;
            public bool Enabled;
            public VisualEffectAsset Asset;
            public uint StartSeed;
            public bool ResetSeedOnPlay;
            public float PlayRate;
            public bool Pause;
        }

        private enum PropertyKind
        {
            Unsupported,
            Bool,
            Int,
            UInt,
            Float,
            Vector2,
            Vector3,
            Vector4,
            Texture,
            Mesh,
            Matrix,
            AnimationCurve,
            Gradient
        }

        private struct ExposedProperty
        {
            public string Name;
            public int NameId;
            public PropertyKind Kind;
        }

        private readonly Dictionary<VisualEffectAsset, List<ExposedProperty>> _exposedProperties = new();
        private readonly PropertyChangeTracker<VisualEffect, PropertyChanges> _properties = new();

        protected override void OnCreate(RecorderContext ctx)
        {
            base.OnCreate(ctx);

            Subscribe<VisualEffect, int>(
                h => VisualEffectHooks.OnPropertySet += h.Invoke, h => VisualEffectHooks.OnPropertySet -= h.Invoke,
                (effect, nameId) => OnPropertySet(effect, nameId, ctx));
            Subscribe<VisualEffect, string>(
                h => VisualEffectHooks.OnEvent += h.Invoke, h => VisualEffectHooks.OnEvent -= h.Invoke,
                (effect, eventName) =>
                    AddEvent(effect, new VisualEffectEvent { SendEventName = eventName }, ctx));
            Subscribe<VisualEffect>(
                h => VisualEffectHooks.OnReinit += h.Invoke, h => VisualEffectHooks.OnReinit -= h.Invoke,
                effect => AddEvent(effect, new VisualEffectEvent { Reinit = true }, ctx));
        }

        protected override void OnStopRecording(RecorderContext ctx)
        {
            base.OnStopRecording(ctx);
            _exposedProperties.Clear();
            _properties.Clear();
        }

        protected override void OnStopRecordingObject(IComponentSafeRef<VisualEffect> objSafeRef, RecorderContext ctx)
        {
            base.OnStopRecordingObject(objSafeRef, ctx);
            _properties.Remove(objSafeRef.Component);
        }

        private void OnPropertySet(VisualEffect effect, int nameId, RecorderContext ctx)
        {
            _properties.MarkChanged(effect, nameId);
        }

        private void AddEvent(VisualEffect effect, VisualEffectEvent sample, RecorderContext ctx)
        {
            if (!TryGetRecorded(effect, ctx, out _))
                return;

            sample.Component = ctx.GetComponentIdentifierPayload(effect);
            AddEventSample(sample);
        }

        protected override VisualEffectCreate CreateCreateSample(ComponentIdentifier id) => new() { Component = id };

        protected override VisualEffectDestroy CreateDestroySample(ComponentIdentifier id) => new() { Component = id };

        protected override VisualEffectUpdate CreateUpdateSample(ComponentIdentifier id) => new() { Component = id };

        protected override State ReadState(VisualEffect effect) => new()
        {
            Effect = effect,
            Enabled = effect.enabled,
            Asset = effect.visualEffectAsset,
            StartSeed = effect.startSeed,
            ResetSeedOnPlay = effect.resetSeedOnPlay,
            PlayRate = effect.playRate,
            Pause = effect.pause
        };

        protected override void WriteChanges(bool full, ref State r, in State c, UpdateSampleBuilder sample,
            RecorderContext ctx)
        {
            if (full)
            {
                // Read once: its getter allocates.
                sample.Get().InitialEventName = c.Effect.initialEventName ?? string.Empty;
                // A full state, e.g. on a keyframe, has every property again.
                _properties.RequestFullState(c.Effect);
            }

            if (StateDiff.Take(full, ref r.Enabled, c.Enabled))
                sample.Get().Enabled = c.Enabled;
            var assetChanged = StateDiff.Take(full, ref r.Asset, c.Asset);
            if (assetChanged)
                sample.Get().VisualEffectAsset = ctx.GetAssetIdentifierPayload(c.Asset);
            if (StateDiff.Take(full, ref r.StartSeed, c.StartSeed))
                sample.Get().StartSeed = c.StartSeed;
            if (StateDiff.Take(full, ref r.ResetSeedOnPlay, c.ResetSeedOnPlay))
                sample.Get().ResetSeedOnPlay = c.ResetSeedOnPlay;
            if (StateDiff.Take(full, ref r.PlayRate, c.PlayRate))
                sample.Get().PlayRate = c.PlayRate;
            if (StateDiff.Take(full, ref r.Pause, c.Pause))
                sample.Get().Pause = c.Pause;

            // An animator writes the exposed properties without notification.
            if (assetChanged || IsAnimated)
                _properties.MarkAllChanged(c.Effect);
            WriteProperties(c, sample, ctx);
        }

        protected override bool TracksAnimators => true;

        // Every exposed property when the effect starts being recorded, changes asset or is animated, else the ones
        // set since.
        private void WriteProperties(in State c, UpdateSampleBuilder sample, RecorderContext ctx)
        {
            var effect = c.Effect;
            if (!_properties.TryTakeChanges(effect, out var changes) || c.Asset == null)
                return;

            foreach (var property in GetExposedProperties(c.Asset))
            {
                if (!changes.AllProperties && !changes.Properties.Contains(property.NameId))
                    continue;

                var payload = ReadProperty(effect, property, ctx);
                if (payload != null)
                    sample.Get().Properties.Add(payload);
            }
        }

        // Null when the value was already recorded.
        private VisualEffectProperty ReadProperty(VisualEffect effect, in ExposedProperty property,
            RecorderContext ctx)
        {
            var id = property.NameId;
            var value = new PropertyValue();

            switch (property.Kind)
            {
                case PropertyKind.Bool:
                    value.Value.x = effect.GetBool(id) ? 1 : 0;
                    break;
                case PropertyKind.Int:
                    value.Int = effect.GetInt(id);
                    break;
                case PropertyKind.UInt:
                    value.Int = effect.GetUInt(id);
                    break;
                case PropertyKind.Float:
                    value.Value.x = effect.GetFloat(id);
                    break;
                case PropertyKind.Vector2:
                    value.Value = effect.GetVector2(id);
                    break;
                case PropertyKind.Vector3:
                    value.Value = effect.GetVector3(id);
                    break;
                case PropertyKind.Vector4:
                    value.Value = effect.GetVector4(id);
                    break;
                case PropertyKind.Texture:
                    value.Object = effect.GetTexture(id);
                    break;
                case PropertyKind.Mesh:
                    value.Object = effect.GetMesh(id);
                    break;
            }

            // Matrices, curves and gradients are not compared, being only set on purpose.
            var compared = property.Kind is not (PropertyKind.Matrix or PropertyKind.AnimationCurve or
                PropertyKind.Gradient);

            if (compared && !_properties.Take(effect, id, value))
                return null;

            var payload = new VisualEffectProperty { Name = property.Name };

            switch (property.Kind)
            {
                case PropertyKind.Bool:
                    payload.BoolValue = value.Value.x != 0;
                    break;
                case PropertyKind.Int:
                    payload.IntValue = (int)value.Int;
                    break;
                case PropertyKind.UInt:
                    payload.UintValue = (uint)value.Int;
                    break;
                case PropertyKind.Float:
                    payload.FloatValue = value.Value.x;
                    break;
                case PropertyKind.Vector2:
                    payload.Vector2Value = ((Vector2)value.Value).ToPayload();
                    break;
                case PropertyKind.Vector3:
                    payload.Vector3Value = ((Vector3)value.Value).ToPayload();
                    break;
                case PropertyKind.Vector4:
                    payload.Vector4Value = value.Value.ToPayload();
                    break;
                case PropertyKind.Texture:
                    payload.TextureValue = ctx.GetAssetIdentifierPayload(value.Object);
                    break;
                case PropertyKind.Mesh:
                    payload.MeshValue = ctx.GetAssetIdentifierPayload(value.Object);
                    break;
                case PropertyKind.Matrix:
                    payload.MatrixValue = effect.GetMatrix4x4(id).ToPayload();
                    break;
                case PropertyKind.AnimationCurve:
                    payload.AnimationCurveValue = effect.GetAnimationCurve(id).ToPayload();
                    break;
                case PropertyKind.Gradient:
                    payload.GradientValue = effect.GetGradient(id).ToPayload();
                    break;
            }

            return payload;
        }

        private List<ExposedProperty> GetExposedProperties(VisualEffectAsset asset)
        {
            if (_exposedProperties.TryGetValue(asset, out var properties))
                return properties;

            var exposed = new List<VFXExposedProperty>();
            asset.GetExposedProperties(exposed);
            properties = new List<ExposedProperty>(exposed.Count);

            foreach (var property in exposed)
            {
                var kind = GetKind(property.type);
                if (kind != PropertyKind.Unsupported)
                    properties.Add(new ExposedProperty
                        { Name = property.name, NameId = Shader.PropertyToID(property.name), Kind = kind });
            }

            _exposedProperties[asset] = properties;
            return properties;
        }

        // Colors are exposed as Vector4. Buffers, skinned mesh renderers and other types are not recorded.
        private static readonly Dictionary<Type, PropertyKind> Kinds = new()
        {
            { typeof(bool), PropertyKind.Bool },
            { typeof(int), PropertyKind.Int },
            { typeof(uint), PropertyKind.UInt },
            { typeof(float), PropertyKind.Float },
            { typeof(Vector2), PropertyKind.Vector2 },
            { typeof(Vector3), PropertyKind.Vector3 },
            { typeof(Vector4), PropertyKind.Vector4 },
            { typeof(Color), PropertyKind.Vector4 },
            { typeof(Mesh), PropertyKind.Mesh },
            { typeof(Matrix4x4), PropertyKind.Matrix },
            { typeof(AnimationCurve), PropertyKind.AnimationCurve },
            { typeof(Gradient), PropertyKind.Gradient }
        };

        private static PropertyKind GetKind(Type type)
        {
            if (Kinds.TryGetValue(type, out var kind))
                return kind;
            return typeof(Texture).IsAssignableFrom(type) ? PropertyKind.Texture : PropertyKind.Unsupported;
        }
    }
}
#endif
