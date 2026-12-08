using System.Collections.Generic;
using Google.Protobuf;
using PLUME.Base.Hooks;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Sample.Unity;
using UnityEngine;

namespace PLUME.Base.Module.Unity.Common
{
    /// <summary>
    /// Records assets of a type not in the bundle (created at runtime, embedded in a scene or generated): created once the
    /// record uses them, destroyed with them whether the hooks see it or not. The derived module records their data.
    /// </summary>
    /// <typeparam name="TSource">The asset a runtime asset can be created from.</typeparam>
    public abstract class UnbundledAssetRecorderModule<TAsset, TSource, TCreate, TDestroy, TUpdate, TEvent> :
        FrameDataRecorderModule<ComponentFrameData<TCreate, TDestroy, TUpdate, TEvent>>, IUnbundledAssetRecorderModule
        where TAsset : Object
        where TSource : Object
        where TCreate : IMessage
        where TDestroy : IMessage
        where TUpdate : IMessage
        where TEvent : IMessage
    {
        // The asset each runtime asset was created from, if any, and its identifier, which a destroyed asset no longer
        // gives.
        private readonly Dictionary<TAsset, (TSource Source, AssetIdentifier Id)> _runtimeAssets = new();
        private readonly List<TAsset> _destroyedWithoutHook = new();

        protected readonly List<TCreate> CreateSamples = new();
        protected readonly List<TDestroy> DestroySamples = new();
        protected readonly List<TUpdate> UpdateSamples = new();
        protected readonly List<TEvent> EventSamples = new();

        protected IReadOnlyDictionary<TAsset, (TSource Source, AssetIdentifier Id)> RuntimeAssets => _runtimeAssets;

        protected abstract TCreate CreateCreateSample(AssetIdentifier id, TAsset asset, TSource source,
            RecorderContext ctx);

        protected abstract TDestroy CreateDestroySample(AssetIdentifier id);

        /// <summary>Collects the samples of the frame, the runtime assets destroyed in it being already recorded.</summary>
        protected abstract void CollectSamples(FrameInfo frameInfo, RecorderContext ctx);

        /// <summary>Called, while the module records, when the record declares an asset of its type that the viewer
        /// cannot load from the bundle.</summary>
        protected abstract void OnUnbundledAssetDeclared(TAsset asset, RecorderContext ctx);

        void IUnbundledAssetRecorderModule.OnUnbundledAssetDeclared(Object asset, RecorderContext ctx)
        {
            if (asset is TAsset typedAsset)
                OnUnbundledAssetDeclared(typedAsset, ctx);
        }

        /// <summary>Forgets what the module holds of a destroyed asset.</summary>
        protected virtual void OnForget(TAsset asset)
        {
        }

        protected override void OnCreate(RecorderContext ctx)
        {
            base.OnCreate(ctx);
            Subscribe<ObjectHooks.OnBeforeDestroyDelegate>(
                h => ObjectHooks.OnBeforeDestroyed += h, h => ObjectHooks.OnBeforeDestroyed -= h,
                (obj, _) =>
                {
                    if (obj is TAsset asset && ctx.IsRecordingWith(this))
                        Forget(asset);
                });
        }

        protected bool IsRuntimeAsset(TAsset asset) => _runtimeAssets.ContainsKey(asset);

        // Created by the engine (with hide flags, e.g. by the render pipeline) and unused by the record.
        protected bool IsEngineAsset(TAsset asset) => asset.hideFlags != HideFlags.None && !IsRuntimeAsset(asset);

        /// <summary>Records the creation of the asset, unless it is already recorded.</summary>
        protected bool TryAddRuntimeAsset(TAsset asset, TSource source, RecorderContext ctx)
        {
            // Added before its creation is recorded, which declares it: its declaration then finds it recorded.
            if (!_runtimeAssets.TryAdd(asset, (source, null)))
                return false;

            var id = ctx.GetAssetIdentifierPayload(asset);
            _runtimeAssets[asset] = (source, id);
            // A source declared by the creation is created first.
            CreateSamples.Add(CreateCreateSample(id, asset, source, ctx));
            return true;
        }

        // Recorded destroyed if it is a runtime asset.
        private void Forget(TAsset asset)
        {
            OnForget(asset);
            if (_runtimeAssets.Remove(asset, out var runtimeAsset))
                DestroySamples.Add(CreateDestroySample(runtimeAsset.Id));
        }

        // Runtime assets destroyed without the hook (e.g. by the engine, with their scene or unhooked code) are recorded
        // destroyed in the frame that finds them.
        protected override void BeforeCollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            base.BeforeCollectFrameData(frameInfo, ctx);

            foreach (var asset in _runtimeAssets.Keys)
            {
                if (asset == null)
                    _destroyedWithoutHook.Add(asset);
            }

            foreach (var asset in _destroyedWithoutHook)
                Forget(asset);
            _destroyedWithoutHook.Clear();
        }

        protected sealed override ComponentFrameData<TCreate, TDestroy, TUpdate, TEvent> CollectFrameData(
            FrameInfo frameInfo, RecorderContext ctx)
        {
            CollectSamples(frameInfo, ctx);

            var frameData = ComponentFrameData<TCreate, TDestroy, TUpdate, TEvent>.Pool.Get();
            frameData.AddCreateSamples(CreateSamples);
            frameData.AddDestroySamples(DestroySamples);
            frameData.AddUpdateSamples(UpdateSamples);
            frameData.AddEventSamples(EventSamples);
            return frameData;
        }

        protected override void AfterCollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            base.AfterCollectFrameData(frameInfo, ctx);
            ClearSamples();
        }

        protected override void OnStopRecording(RecorderContext ctx)
        {
            base.OnStopRecording(ctx);
            _runtimeAssets.Clear();
            _destroyedWithoutHook.Clear();
            ClearSamples();
        }

        private void ClearSamples()
        {
            CreateSamples.Clear();
            DestroySamples.Clear();
            UpdateSamples.Clear();
            EventSamples.Clear();
        }
    }
}
