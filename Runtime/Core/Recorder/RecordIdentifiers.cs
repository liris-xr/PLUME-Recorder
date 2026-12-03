using System;
using Google.Protobuf;
using PLUME.Sample.Unity;

namespace PLUME.Core.Recorder
{
    /// <summary>
    /// The ids of a record's game objects, components and assets, numbered per kind from 1 (0 is none), which samples
    /// refer to them by instead of their GUIDs. Each is declared once, before its first use, as a timeless sample:
    /// written again at the start of every keyframe segment, it lets a reader starting at any keyframe resolve every id.
    /// </summary>
    internal sealed class RecordIdentifiers
    {
        private readonly Action<IMessage> _declare;
        private uint _lastGameObjectId;
        private uint _lastComponentId;
        private uint _lastAssetId;

        /// <param name="declare">Records a declaration; null to only number the objects, outside of a recording.
        /// </param>
        internal RecordIdentifiers(Action<IMessage> declare)
        {
            _declare = declare;
        }

        internal uint DeclareGameObject(string guid, string transformGuid)
        {
            var id = ++_lastGameObjectId;
            _declare?.Invoke(new GameObjectDeclaration { Id = id, Guid = guid, TransformGuid = transformGuid });
            return id;
        }

        internal uint DeclareComponent(string guid, GameObjectIdentifier gameObject)
        {
            var id = ++_lastComponentId;
            _declare?.Invoke(new ComponentDeclaration { Id = id, Guid = guid, GameObject = gameObject });
            return id;
        }

        internal uint DeclareAsset(string guid, string assetBundlePath, long localFileId)
        {
            var id = ++_lastAssetId;
            _declare?.Invoke(new AssetDeclaration
                { Id = id, Guid = guid, AssetBundlePath = assetBundlePath, LocalFileId = localFileId });
            return id;
        }
    }
}
