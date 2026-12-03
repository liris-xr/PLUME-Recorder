using System;
using PLUME.Core.Object;
using Unity.Burst;
using Unity.Collections;
using Guid = PLUME.Core.Guid;

namespace PLUME.Sample.ProtoBurst.Unity
{
    [BurstCompile]
    public readonly struct AssetIdentifier : IObjectIdentifier, IEquatable<AssetIdentifier>
    {
        public static AssetIdentifier Null { get; } = new(0, Guid.Null, "", 0);

        public readonly int RuntimeId;
        public readonly Guid Guid;
        public readonly FixedString512Bytes AssetPath;

        // The asset within its file, the GUID being the file's: 0 if unknown.
        public readonly long LocalFileId;

        public AssetIdentifier(int runtimeId, Guid guid, FixedString512Bytes assetPath, long localFileId)
        {
            RuntimeId = runtimeId;
            Guid = guid;
            AssetPath = assetPath;
            LocalFileId = localFileId;
        }

        public bool Equals(AssetIdentifier other)
        {
            return RuntimeId.Equals(other.RuntimeId);
        }

        public override int GetHashCode()
        {
            return RuntimeId.GetHashCode();
        }
    }
}