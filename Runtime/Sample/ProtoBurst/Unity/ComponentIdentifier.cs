using System;
using PLUME.Core.Object;
using Unity.Burst;
using Guid = PLUME.Core.Guid;

namespace PLUME.Sample.ProtoBurst.Unity
{
    [BurstCompile]
    public readonly struct ComponentIdentifier : IObjectIdentifier, IEquatable<ComponentIdentifier>
    {
        public static ComponentIdentifier Null { get; } = new(0, Guid.Null, GameObjectIdentifier.Null);

        public readonly int RuntimeId;
        public readonly Guid Guid;

        public readonly GameObjectIdentifier GameObject;

        public ComponentIdentifier(int runtimeId, Guid guid, GameObjectIdentifier gameObject)
        {
            RuntimeId = runtimeId;
            Guid = guid;
            GameObject = gameObject;
        }

        public bool Equals(ComponentIdentifier other)
        {
            return RuntimeId == other.RuntimeId && Guid.Equals(other.Guid);
        }

        public override int GetHashCode()
        {
            return RuntimeId;
        }
    }
}