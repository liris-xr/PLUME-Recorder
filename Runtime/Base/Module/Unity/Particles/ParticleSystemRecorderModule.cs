#if PARTICLE_SYSTEM_ENABLED
using System.Collections.Generic;
using PLUME.Base.Hooks;
using PLUME.Base.Module.Unity.Common;
using PLUME.Core.Object.SafeRef;
using PLUME.Core.Recorder;
using PLUME.Sample.Unity;
using UnityEngine;
using UnityEngine.Scripting;
using UnityRuntimeGuid;
using static PLUME.Core.Utils.SampleUtils;
using Object = UnityEngine.Object;

namespace PLUME.Base.Module.Unity.Particles
{
    /// <summary>
    /// Records particle systems without their particles: their settings come from the prefab they were instantiated
    /// from, or from the settings exported with their scene, and a player re-simulates them with the recorded seed,
    /// events and frame time steps, which is deterministic.
    /// </summary>
    [Preserve]
    public class ParticleSystemRecorderModule : PolledComponentRecorderModule<ParticleSystem,
        ParticleSystemRecorderModule.State, ParticleSystemCreate, ParticleSystemDestroy, ParticleSystemUpdate,
        ParticleSystemEvent>
    {
        public struct State
        {
            public ParticleSystem System;
            public bool IsPlaying;
            public bool IsPaused;
            public bool IsEmitting;
            public uint RandomSeed;
        }

        // Prefab and path of the systems instantiated from a prefab.
        private readonly Dictionary<ParticleSystem, (Object Prefab, string Path)> _prefabSources = new();

        // Scene system each system instantiated from a scene object was copied from.
        private readonly Dictionary<ParticleSystem, ParticleSystem> _sceneSources = new();

        private readonly List<ParticleSystem> _systems = new();

        protected override void OnCreate(RecorderContext ctx)
        {
            base.OnCreate(ctx);

            Subscribe<ObjectHooks.OnInstantiatedDelegate>(
                h => ObjectHooks.OnInstantiated += h, h => ObjectHooks.OnInstantiated -= h,
                (original, instance) => OnInstantiated(original, instance, ctx));
            Subscribe<ParticleSystemHooks.OnClearedDelegate>(
                h => ParticleSystemHooks.OnCleared += h, h => ParticleSystemHooks.OnCleared -= h,
                (system, withChildren) => AddEvents(system, withChildren,
                    new ParticleSystemEvent { Clear = new ParticleSystemEvent.Types.Clear() }, ctx));
            Subscribe<ParticleSystemHooks.OnEmittedDelegate>(
                h => ParticleSystemHooks.OnEmitted += h, h => ParticleSystemHooks.OnEmitted -= h,
                (system, count) => AddEvents(system, false,
                    new ParticleSystemEvent { Emit = new ParticleSystemEvent.Types.Emit { Count = count } }, ctx));
            Subscribe<ParticleSystemHooks.OnSimulatedDelegate>(
                h => ParticleSystemHooks.OnSimulated += h, h => ParticleSystemHooks.OnSimulated -= h,
                (system, time, withChildren, restart, fixedTimeStep) =>
                    AddEvents(system, withChildren, new ParticleSystemEvent
                    {
                        Simulate = new ParticleSystemEvent.Types.Simulate
                            { Time = time, Restart = restart, FixedTimeStep = fixedTimeStep }
                    }, ctx));
        }

        protected override void OnStopRecording(RecorderContext ctx)
        {
            base.OnStopRecording(ctx);
            _prefabSources.Clear();
            _sceneSources.Clear();
        }

        protected override void OnStopRecordingObject(IComponentSafeRef<ParticleSystem> objSafeRef,
            RecorderContext ctx)
        {
            base.OnStopRecordingObject(objSafeRef, ctx);
            _prefabSources.Remove(objSafeRef.Component);
            _sceneSources.Remove(objSafeRef.Component);
        }

        // Notified before the instance's creation is recorded.
        private void OnInstantiated(Object original, Object instance, RecorderContext ctx)
        {
            if (!ctx.IsRecordingWith(this) || original is not UnityEngine.GameObject originalRoot ||
                instance is not UnityEngine.GameObject instanceRoot)
                return;

            instanceRoot.GetComponentsInChildren(true, _systems);
            var isPrefab = !originalRoot.scene.IsValid();

            foreach (var system in _systems)
            {
                var path = GetPath(instanceRoot.transform, system.transform);

                if (isPrefab)
                {
                    _prefabSources[system] = (originalRoot, path);
                }
                else
                {
                    var source = FindByPath(originalRoot.transform, path);
                    if (source != null && source.TryGetComponent<ParticleSystem>(out var sourceSystem))
                        _sceneSources[system] = sourceSystem;
                }
            }

            _systems.Clear();
        }

        // Sibling indices, robust to renamed or homonymous objects.
        private static string GetPath(UnityEngine.Transform root, UnityEngine.Transform target)
        {
            var indices = new List<string>();

            for (var t = target; t != root; t = t.parent)
                indices.Add(t.GetSiblingIndex().ToString());

            indices.Reverse();
            return string.Join("/", indices);
        }

        private static UnityEngine.Transform FindByPath(UnityEngine.Transform root, string path)
        {
            if (path.Length == 0)
                return root;

            foreach (var index in path.Split('/'))
            {
                var i = int.Parse(index);
                if (i >= root.childCount)
                    return null;
                root = root.GetChild(i);
            }

            return root;
        }

        private void AddEvents(ParticleSystem system, bool withChildren, ParticleSystemEvent sample,
            RecorderContext ctx)
        {
            if (!ctx.IsRecordingWith(this))
                return;

            if (withChildren)
                system.GetComponentsInChildren(true, _systems);
            else
                _systems.Add(system);

            foreach (var target in _systems)
            {
                if (!IsRecordingObject(ctx.SafeRefProvider.GetOrCreateComponentSafeRef(target)))
                    continue;

                var targetSample = sample.Clone();
                targetSample.Component = ctx.GetComponentIdentifierPayload(target);
                AddEventSample(targetSample);
            }

            _systems.Clear();
        }

        protected override ParticleSystemCreate CreateCreateSample(ComponentIdentifier id) => new() { Component = id };

        protected override ParticleSystemDestroy CreateDestroySample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override ParticleSystemUpdate CreateUpdateSample(ComponentIdentifier id) => new() { Component = id };

        protected override State ReadState(ParticleSystem system) => new()
        {
            System = system,
            IsPlaying = system.isPlaying,
            IsPaused = system.isPaused,
            IsEmitting = system.isEmitting,
            RandomSeed = system.randomSeed
        };

        protected override void WriteChanges(bool full, ref State r, in State c, UpdateSampleBuilder sample,
            RecorderContext ctx)
        {
            if (full)
                WriteSource(c.System, sample.Get(), ctx);

            // A new seed, or emitting again while stopped particles are still alive, means the system was played. A full
            // state (e.g. on a keyframe) plays it again: a replay ignores it for a system playing with that seed.
            var played = c.IsPlaying && !c.IsPaused && (full || !r.IsPlaying || r.IsPaused ||
                                                        r.RandomSeed != c.RandomSeed || (!r.IsEmitting && c.IsEmitting));

            if (played)
                AddEvent(c.System, new ParticleSystemEvent
                    { Play = new ParticleSystemEvent.Types.Play { RandomSeed = c.RandomSeed } }, ctx);
            else if (!full && c.IsPaused && !r.IsPaused)
                AddEvent(c.System, new ParticleSystemEvent { Pause = new ParticleSystemEvent.Types.Pause() }, ctx);
            // Not playing either when stopped with its particles cleared.
            else if (!full && r.IsEmitting && !c.IsEmitting)
                AddEvent(c.System, new ParticleSystemEvent { Stop = new ParticleSystemEvent.Types.Stop() }, ctx);

            r = c;
        }

        private void AddEvent(ParticleSystem system, ParticleSystemEvent sample, RecorderContext ctx)
        {
            sample.Component = ctx.GetComponentIdentifierPayload(system);
            AddEventSample(sample);
        }

        private void WriteSource(ParticleSystem system, ParticleSystemUpdate sample, RecorderContext ctx)
        {
            if (_prefabSources.TryGetValue(system, out var prefabSource))
            {
                sample.Source = ctx.GetAssetIdentifierPayload(prefabSource.Prefab);
                sample.SourcePath = prefabSource.Path;
            }
            else
            {
                // Copies of copies resolve to the scene system the settings were exported from.
                var sceneSource = system;
                while (_sceneSources.TryGetValue(sceneSource, out var copied))
                    sceneSource = copied;

                if (_prefabSources.TryGetValue(sceneSource, out prefabSource))
                {
                    sample.Source = ctx.GetAssetIdentifierPayload(prefabSource.Prefab);
                    sample.SourcePath = prefabSource.Path;
                }
                else
                {
                    // Named by the registry GUIDs when exported, which a duplicated scene does not make unique.
                    var registry = SceneGuidRegistry.GetOrCreate(sceneSource.gameObject.scene);
                    if (registry.TryGetEntry(sceneSource, out var entry))
                        sample.SourceSceneSystem = new ParticleSystemUpdate.Types.ExportedSystem
                            { SceneGuid = registry.SceneGuid, ComponentGuid = entry.guid };
                }
            }

            var subEmitters = system.subEmitters;
            if (subEmitters.subEmittersCount == 0)
                return;

            sample.SubEmitters = new ParticleSystemUpdate.Types.SubEmitters();

            for (var i = 0; i < subEmitters.subEmittersCount; i++)
            {
                sample.SubEmitters.SubEmitters_.Add(new SubEmitter
                {
                    System = ctx.GetComponentIdentifierPayload(subEmitters.GetSubEmitterSystem(i)),
                    Type = ToPayload(subEmitters.GetSubEmitterType(i)),
                    Properties = (int)subEmitters.GetSubEmitterProperties(i),
                    EmitProbability = subEmitters.GetSubEmitterEmitProbability(i)
                });
            }
        }

        private static SubEmitterType ToPayload(ParticleSystemSubEmitterType type)
        {
            return type switch
            {
                ParticleSystemSubEmitterType.Birth => SubEmitterType.Birth,
                ParticleSystemSubEmitterType.Collision => SubEmitterType.Collision,
                ParticleSystemSubEmitterType.Death => SubEmitterType.Death,
                ParticleSystemSubEmitterType.Trigger => SubEmitterType.Trigger,
                ParticleSystemSubEmitterType.Manual => SubEmitterType.Manual,
                _ => UnknownEnumValue<ParticleSystemSubEmitterType, SubEmitterType>(type)
            };
        }
    }
}
#endif
