using System;
using PLUME.Core.Object;
using Unity.Burst;
using Guid = PLUME.Core.Guid;

namespace PLUME.Sample.ProtoBurst.Unity
{
    [BurstCompile]
    public readonly struct GameObjectIdentifier : IObjectIdentifier,
        IEquatable<GameObjectIdentifier>
    {
        public static GameObjectIdentifier Null { get; } = new(0, Guid.Null, 0, Guid.Null);

        public readonly int RuntimeId;
        public readonly Guid Guid;

        public readonly int TransformRuntimeId;
        public readonly Guid TransformGuid;

        public GameObjectIdentifier(int runtimeId, Guid guid, int transformRuntimeId, Guid transformGuid)
        {
            RuntimeId = runtimeId;
            Guid = guid;
            TransformRuntimeId = transformRuntimeId;
            TransformGuid = transformGuid;
        }

        public bool Equals(GameObjectIdentifier other)
        {
            return RuntimeId.Equals(other.RuntimeId);
        }

        public override int GetHashCode()
        {
            return RuntimeId.GetHashCode();
        }
    }
}