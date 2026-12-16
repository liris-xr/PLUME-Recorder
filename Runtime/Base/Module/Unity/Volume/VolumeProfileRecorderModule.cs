#if CORE_RP_ENABLED
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using PLUME.Base.Hooks;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Sample.Unity.URP;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Scripting;
using static PLUME.Core.Utils.SampleUtils;
using Object = UnityEngine.Object;
using ParameterSample = PLUME.Sample.Unity.URP.VolumeParameter;
using VolumeProfileFrameData = PLUME.Base.Module.Unity.Common.ComponentFrameData<
    PLUME.Sample.Unity.URP.VolumeProfileCreate,
    PLUME.Sample.Unity.URP.VolumeProfileDestroy,
    PLUME.Sample.Unity.URP.VolumeComponentUpdate,
    Google.Protobuf.WellKnownTypes.Empty>;

namespace PLUME.Base.Module.Unity.Volume
{
    /// <summary>
    /// Records the volume profiles of the recorded volumes that are not in the bundle: the ones instantiated for a
    /// volume (<c>Volume.profile</c>) and the ones created by scripts. Their overrides are polled every frame, the
    /// hash of each component telling whether one of its parameters changed.
    /// </summary>
    [Preserve]
    public class VolumeProfileRecorderModule :
        ComponentRecorderModule<UnityEngine.Rendering.Volume, VolumeProfileFrameData>
    {
        private sealed class RecordedComponent
        {
            public int Hash;
            public bool Active;
            public int[] ParameterHashes;
            public string[] ParameterNames;
        }

        private static readonly Dictionary<Type, PropertyInfo> ValueProperties = new();

        // The recorded state of the runtime profiles, created again at keyframes.
        private readonly Dictionary<VolumeProfile, Dictionary<VolumeComponent, RecordedComponent>> _profiles = new();
        // Every runtime profile created, whose destruction is recorded, with its identifier, which a destroyed profile no
        // longer gives.
        private readonly Dictionary<VolumeProfile, Sample.Unity.AssetIdentifier> _createdProfiles = new();
        private readonly List<VolumeProfile> _destroyedWithoutHook = new();
        private readonly HashSet<VolumeProfile> _bundledProfiles = new();
        private readonly HashSet<VolumeProfile> _polledProfiles = new();

        private readonly List<VolumeProfileCreate> _createSamples = new();
        private readonly List<VolumeProfileDestroy> _destroySamples = new();
        private readonly List<VolumeComponentUpdate> _updateSamples = new();

        protected override void OnCreate(RecorderContext ctx)
        {
            base.OnCreate(ctx);
            Subscribe<Object, bool>(
                h => ObjectHooks.OnBeforeDestroyed += h.Invoke, h => ObjectHooks.OnBeforeDestroyed -= h.Invoke,
                (obj, _) =>
                {
                    if (obj is VolumeProfile profile)
                        Forget(profile);
                });
        }

        // Recorded destroyed if it is a runtime profile.
        private void Forget(VolumeProfile profile)
        {
            _profiles.Remove(profile);
            if (_createdProfiles.Remove(profile, out var profileId))
                _destroySamples.Add(new VolumeProfileDestroy { Profile = profileId });
        }

        // Runtime profiles destroyed without the hook (e.g. by the engine or unhooked code) are recorded destroyed in the
        // frame that finds them.
        protected override void BeforeCollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            base.BeforeCollectFrameData(frameInfo, ctx);

            foreach (var profile in _createdProfiles.Keys)
            {
                if (profile == null)
                    _destroyedWithoutHook.Add(profile);
            }

            foreach (var profile in _destroyedWithoutHook)
                Forget(profile);
            _destroyedWithoutHook.Clear();
        }

        protected override void OnStopRecording(RecorderContext ctx)
        {
            base.OnStopRecording(ctx);
            _profiles.Clear();
            _createdProfiles.Clear();
            _bundledProfiles.Clear();
            ClearSamples();
        }

        // The runtime profiles are created again with their full state when polled.
        protected override void OnKeyframe(RecorderContext ctx)
        {
            base.OnKeyframe(ctx);
            _profiles.Clear();
        }

        protected override VolumeProfileFrameData CollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            foreach (var (_, objSafeRef) in RecordedComponents)
            {
                try
                {
                    var volume = objSafeRef.Component;
                    if (volume == null)
                        continue;

                    var profile = volume.HasInstantiatedProfile() ? volume.profile : volume.sharedProfile;
                    if (profile != null && _polledProfiles.Add(profile))
                        PollProfile(profile, volume, ctx);
                }
                catch (Exception e)
                {
                    StopRecordingFailedObject(objSafeRef, nameof(PollProfile), e, ctx);
                }
            }

            _polledProfiles.Clear();

            var frameData = VolumeProfileFrameData.Pool.Get();
            frameData.AddCreateSamples(_createSamples);
            frameData.AddDestroySamples(_destroySamples);
            frameData.AddUpdateSamples(_updateSamples);
            return frameData;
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

        private void PollProfile(VolumeProfile profile, UnityEngine.Rendering.Volume volume, RecorderContext ctx)
        {
            if (_bundledProfiles.Contains(profile))
                return;

            var profileId = ctx.GetAssetIdentifierPayload(profile);

            if (!_profiles.TryGetValue(profile, out var components))
            {
                // Bundled profiles are replayed as they are.
                if (!ctx.SafeRefProvider.GetOrCreateAssetSafeRef(profile).Identifier.AssetPath.IsEmpty)
                {
                    _bundledProfiles.Add(profile);
                    return;
                }

                components = new Dictionary<VolumeComponent, RecordedComponent>();
                _profiles[profile] = components;
                _createdProfiles[profile] = profileId;

                var sample = new VolumeProfileCreate { Profile = profileId };
                if (volume.HasInstantiatedProfile() && volume.sharedProfile != null)
                    sample.Source = ctx.GetAssetIdentifierPayload(volume.sharedProfile);
                _createSamples.Add(sample);
            }

            foreach (var component in profile.components)
            {
                if (component != null)
                    PollComponent(profileId, component, components, ctx);
            }
        }

        // shortcut: a component removed from a runtime profile stays in the replayed one, upgrade with a
        // VolumeComponentRemove sample if scripts remove overrides at runtime.
        private void PollComponent(Sample.Unity.AssetIdentifier profileId, VolumeComponent component,
            Dictionary<VolumeComponent, RecordedComponent> components, RecorderContext ctx)
        {
            var hash = component.GetHashCode();
            var parameters = component.parameters;
            var full = !components.TryGetValue(component, out var recorded);

            if (full)
            {
                recorded = new RecordedComponent
                {
                    ParameterHashes = new int[parameters.Count],
                    ParameterNames = GetParameterNames(component, parameters.Count)
                };
                components[component] = recorded;
            }
            else if (recorded.Hash == hash && recorded.Active == component.active)
            {
                return;
            }

            var sample = new VolumeComponentUpdate { Profile = profileId, Type = component.GetType().FullName };
            if (full || recorded.Active != component.active)
                sample.Active = component.active;

            for (var i = 0; i < parameters.Count; i++)
            {
                var parameterHash = parameters[i].GetHashCode();
                if (!full && parameterHash == recorded.ParameterHashes[i])
                    continue;

                recorded.ParameterHashes[i] = parameterHash;
                sample.Parameters.Add(ToPayload(recorded.ParameterNames[i], parameters[i], ctx));
            }

            recorded.Hash = hash;
            recorded.Active = component.active;
            _updateSamples.Add(sample);
        }

        /// <summary>
        /// The names of the parameters, in the order of <c>VolumeComponent.parameters</c>, which Unity finds the same
        /// way: fields by declaration, nested in class fields. Indices if the parameters do not match.
        /// </summary>
        private static string[] GetParameterNames(VolumeComponent component, int count)
        {
            var names = new List<string>(count);
            AddParameterNames(component, "", names);
            return names.Count == count ? names.ToArray() : Enumerable.Range(0, count).Select(i => $"{i}").ToArray();
        }

        private static void AddParameterNames(object obj, string prefix, List<string> names)
        {
            if (obj == null)
                return;

            var fields = obj.GetType().GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .OrderBy(field => field.MetadataToken);

            foreach (var field in fields)
            {
                if (field.FieldType.IsSubclassOf(typeof(UnityEngine.Rendering.VolumeParameter)))
                    names.Add(prefix + field.Name);
                else if (!field.FieldType.IsArray && field.FieldType.IsClass)
                    AddParameterNames(field.GetValue(obj), prefix + field.Name + ".", names);
            }
        }

        private static ParameterSample ToPayload(string name, UnityEngine.Rendering.VolumeParameter parameter,
            RecorderContext ctx)
        {
            var type = parameter.GetType();
            if (!ValueProperties.TryGetValue(type, out var valueProperty))
                ValueProperties[type] = valueProperty = type.GetProperty("value");

            var sample = new ParameterSample { Name = name, OverrideState = parameter.overrideState };

            // Values of other types (e.g. curves) are not recorded: only their override state is.
            switch (valueProperty?.GetValue(parameter))
            {
                case float value:
                    sample.FloatValue = value;
                    break;
                case int value:
                    sample.IntValue = value;
                    break;
                case bool value:
                    sample.BoolValue = value;
                    break;
                case Enum value:
                    sample.IntValue = Convert.ToInt32(value);
                    break;
                case LayerMask value:
                    sample.IntValue = value.value;
                    break;
                case Color value:
                    sample.ColorValue = value.ToPayload();
                    break;
                case Vector2 value:
                    sample.VectorValue = ((Vector4)value).ToPayload();
                    break;
                case Vector3 value:
                    sample.VectorValue = ((Vector4)value).ToPayload();
                    break;
                case Vector4 value:
                    sample.VectorValue = value.ToPayload();
                    break;
                case Object value:
                    sample.ObjectValue = ctx.GetAssetIdentifierPayload(value);
                    break;
            }

            return sample;
        }
    }
}
#endif
