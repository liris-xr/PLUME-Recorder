using System;
using PLUME.Sample.ProtoBurst.Unity;
using UnityEngine;

namespace PLUME.Core.Object.SafeRef
{
    // TODO: make this alloc free
    public class GameObjectSafeRef : IObjectSafeRef<GameObjectIdentifier>, IEquatable<GameObjectSafeRef>,
        IIdentifierPayloadCache<PLUME.Sample.Unity.GameObjectIdentifier>
    {
        public static readonly GameObjectSafeRef Null = new();

        public readonly GameObject GameObject;
        public readonly GameObjectIdentifier Identifier;

        public GameObject Object => GameObject;
        UnityEngine.Object IObjectSafeRef.Object => GameObject;
        IObjectIdentifier IObjectSafeRef.Identifier => Identifier;
        GameObjectIdentifier IObjectSafeRef<GameObjectIdentifier>.Identifier => Identifier;

        public bool IsNull => Identifier.Equals(GameObjectIdentifier.Null);

        private PLUME.Sample.Unity.GameObjectIdentifier _payload;

        PLUME.Sample.Unity.GameObjectIdentifier IIdentifierPayloadCache<PLUME.Sample.Unity.GameObjectIdentifier>.Payload
        {
            get => _payload;
            set => _payload = value;
        }

        object IIdentifierPayloadCache<PLUME.Sample.Unity.GameObjectIdentifier>.Owner { get; set; }

        internal GameObjectSafeRef()
        {
            Identifier = GameObjectIdentifier.Null;
            GameObject = null;
        }

        internal GameObjectSafeRef(GameObject go, Guid guid, Guid transformGuid)
        {
            Identifier = new GameObjectIdentifier(go.GetInstanceID(), guid, go.transform.GetInstanceID(),
                transformGuid);
            GameObject = go;
        }

        public bool Equals(GameObjectSafeRef other)
        {
            if (ReferenceEquals(null, other)) return false;
            if (ReferenceEquals(this, other)) return true;
            return Identifier.Equals(other.Identifier);
        }

        public bool Equals(IObjectSafeRef<GameObjectIdentifier> other)
        {
            return other is GameObjectSafeRef gameObjectSafeRef && Equals(gameObjectSafeRef);
        }

        public bool Equals(IObjectSafeRef other)
        {
            return other is GameObjectSafeRef gameObjectSafeRef && Equals(gameObjectSafeRef);
        }

        public override bool Equals(object obj)
        {
            if (ReferenceEquals(null, obj)) return false;
            if (ReferenceEquals(this, obj)) return true;
            if (obj.GetType() != this.GetType()) return false;
            return Equals((GameObjectSafeRef)obj);
        }

        public override int GetHashCode()
        {
            return Identifier.GetHashCode();
        }

        public override string ToString()
        {
            return (GameObject == null ? "null" : GameObject.name) + $" ({typeof(GameObject)}): {Identifier}";
        }
    }
}