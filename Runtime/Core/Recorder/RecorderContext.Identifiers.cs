using PLUME.Core.Object.SafeRef;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Sample.Unity;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PLUME.Core.Recorder
{
    /// <summary>
    /// The identifiers samples refer to the recorded objects by: the objects are identified by the context's safe
    /// refs, numbered and declared in the current record.
    /// </summary>
    public partial class RecorderContext
    {
        // Id 0 is none.
        private static readonly AssetIdentifier NullAssetIdentifierPayload = new();
        private static readonly GameObjectIdentifier NullGameObjectIdentifierPayload = new();
        private static readonly ComponentIdentifier NullComponentIdentifierPayload = new();

        // Numbers the objects outside of a recording, e.g. in tests: nothing is declared then.
        private readonly RecordIdentifiers _unrecordedIdentifiers = new(null);

        private RecordIdentifiers Identifiers => CurrentRecord?.Identifiers ?? _unrecordedIdentifiers;

        public AssetIdentifier GetAssetIdentifierPayload(UnityEngine.Object obj)
        {
            return obj == null
                ? NullAssetIdentifierPayload
                : GetAssetIdentifierPayload(SafeRefProvider.GetOrCreateAssetSafeRef(obj));
        }

        /// <summary>
        /// The asset's identifier, declared at its first use in the record. An asset the viewer cannot load from the
        /// bundle (created at runtime, embedded in a scene or generated, e.g. by a package, in the editor or at build
        /// time) is then given to the <see cref="IUnbundledAssetRecorderModule"/>s, which record its data.
        /// </summary>
        public AssetIdentifier GetAssetIdentifierPayload(IAssetSafeRef asset)
        {
            if (asset.IsNull)
            {
                return NullAssetIdentifierPayload;
            }

            var identifiers = Identifiers;
            var cache = (IIdentifierPayloadCache<AssetIdentifier>)asset;
            AssetIdentifier payload;
            lock (identifiers)
            {
                if (cache.Payload != null && cache.Owner == identifiers)
                    return cache.Payload;

                cache.Owner = identifiers;
                payload = cache.Payload = new AssetIdentifier
                {
                    Id = identifiers.DeclareAsset(asset.Identifier.Guid.ToString(),
                        asset.Identifier.AssetPath.ToString(), asset.Identifier.LocalFileId)
                };
            }

            if (asset.Identifier.AssetPath.IsEmpty)
            {
                foreach (var module in _unbundledAssetRecorderModules)
                {
                    if (IsRecordingWith(module))
                        module.OnUnbundledAssetDeclared(asset.Asset, this);
                }
            }

            return payload;
        }

        public ComponentIdentifier GetComponentIdentifierPayload(Component component)
        {
            return component == null
                ? NullComponentIdentifierPayload
                : GetComponentIdentifierPayload(SafeRefProvider.GetOrCreateComponentSafeRef(component));
        }

        public ComponentIdentifier GetComponentIdentifierPayload(IComponentSafeRef component)
        {
            if (component.IsNull)
            {
                return NullComponentIdentifierPayload;
            }

            var identifiers = Identifiers;
            var cache = (IIdentifierPayloadCache<ComponentIdentifier>)component;
            lock (identifiers)
            {
                if (cache.Payload != null && cache.Owner == identifiers)
                    return cache.Payload;

                // Declared before the component, which refers to it.
                var gameObject = GetGameObjectIdentifierPayload(component.GameObjectSafeRef);
                cache.Owner = identifiers;
                return cache.Payload = new ComponentIdentifier
                {
                    Id = identifiers.DeclareComponent(component.Identifier.Guid.ToString(), gameObject)
                };
            }
        }

        public GameObjectIdentifier GetGameObjectIdentifierPayload(GameObject go)
        {
            return go == null
                ? NullGameObjectIdentifierPayload
                : GetGameObjectIdentifierPayload(SafeRefProvider.GetOrCreateGameObjectSafeRef(go));
        }

        public GameObjectIdentifier GetGameObjectIdentifierPayload(GameObjectSafeRef go)
        {
            if (go.IsNull)
            {
                return NullGameObjectIdentifierPayload;
            }

            var identifiers = Identifiers;
            var cache = (IIdentifierPayloadCache<GameObjectIdentifier>)go;
            lock (identifiers)
            {
                if (cache.Payload != null && cache.Owner == identifiers)
                    return cache.Payload;

                cache.Owner = identifiers;
                return cache.Payload = new GameObjectIdentifier
                {
                    Id = identifiers.DeclareGameObject(go.Identifier.Guid.ToString(),
                        go.Identifier.TransformGuid.ToString())
                };
            }
        }

        public SceneIdentifier GetSceneIdentifierPayload(Scene scene)
        {
            return GetSceneIdentifierPayload(SafeRefProvider.GetOrCreateSceneSafeRef(scene));
        }

        public SceneIdentifier GetSceneIdentifierPayload(SceneSafeRef sceneSafeRef)
        {
            var cache = (IIdentifierPayloadCache<SceneIdentifier>)sceneSafeRef;
            return cache.Payload ??= new SceneIdentifier
            {
                Guid = sceneSafeRef.Guid.ToString(),
                AssetBundlePath = sceneSafeRef.Path,
                Name = sceneSafeRef.Scene.name ?? "",
                RuntimeId = sceneSafeRef.Scene.handle
            };
        }
    }
}
