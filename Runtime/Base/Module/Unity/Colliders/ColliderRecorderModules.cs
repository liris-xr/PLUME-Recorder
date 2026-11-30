#if PHYSICS_ENABLED
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using PLUME.Base.Module.Unity.Common;
using PLUME.Sample.Unity;
using UnityEngine.Scripting;
using static PLUME.Core.Utils.SampleUtils;

namespace PLUME.Sample.Unity
{
    public interface IColliderUpdate
    {
        ColliderProperties Collider { get; set; }
    }

    public partial class BoxColliderUpdate : IColliderUpdate
    {
    }

    public partial class SphereColliderUpdate : IColliderUpdate
    {
    }

    public partial class CapsuleColliderUpdate : IColliderUpdate
    {
    }

    public partial class MeshColliderUpdate : IColliderUpdate
    {
    }

    public partial class CharacterControllerUpdate : IColliderUpdate
    {
    }
}

namespace PLUME.Base.Module.Unity.Colliders
{
    public struct ColliderState<TShape> where TShape : struct
    {
        public bool Enabled;
        public bool IsTrigger;
        public UnityEngine.Object Material;
        public float ContactOffset;
        public TShape Shape;
    }

    /// <summary>Records the properties shared by every collider type, the subclass recording the shape.</summary>
    public abstract class ColliderRecorderModule<TC, TShape, TCreate, TUpdate> : PolledComponentRecorderModule<TC,
        ColliderState<TShape>, TCreate, ColliderDestroy, TUpdate, Empty>
        where TC : UnityEngine.Collider
        where TShape : struct
        where TCreate : IMessage
        where TUpdate : IMessage, IColliderUpdate
    {
        protected override bool PollOnlyChanged => true;

        protected abstract TShape ReadShape(TC collider);

        protected abstract void WriteShapeChanges(bool has, in TShape p, in TShape c, UpdateSampleBuilder sample);

        protected override ColliderDestroy CreateDestroySample(ComponentIdentifier id) => new() { Component = id };

        protected sealed override ColliderState<TShape> ReadState(TC collider) => new()
        {
            Enabled = collider.enabled,
            IsTrigger = collider.isTrigger,
            Material = collider.sharedMaterial,
            ContactOffset = collider.contactOffset,
            Shape = ReadShape(collider)
        };

        protected sealed override void WriteChanges(bool has, in ColliderState<TShape> p, in ColliderState<TShape> c,
            UpdateSampleBuilder sample)
        {
            if (StateDiff.Changed(has, p.Enabled, c.Enabled))
                GetProperties(sample).Enabled = c.Enabled;
            if (StateDiff.Changed(has, p.IsTrigger, c.IsTrigger))
                GetProperties(sample).IsTrigger = c.IsTrigger;
            if (StateDiff.Changed(has, p.Material, c.Material))
                GetProperties(sample).Material = GetAssetIdentifierPayload(c.Material);
            if (StateDiff.Changed(has, p.ContactOffset, c.ContactOffset))
                GetProperties(sample).ContactOffset = c.ContactOffset;

            WriteShapeChanges(has, p.Shape, c.Shape, sample);
        }

        private static ColliderProperties GetProperties(UpdateSampleBuilder sample)
        {
            var update = sample.Get();
            return update.Collider ??= new ColliderProperties();
        }
    }

    public struct BoxShape
    {
        public UnityEngine.Vector3 Center;
        public UnityEngine.Vector3 Size;
    }

    [Preserve]
    public class BoxColliderRecorderModule : ColliderRecorderModule<UnityEngine.BoxCollider, BoxShape,
        BoxColliderCreate, BoxColliderUpdate>
    {
        protected override BoxColliderCreate CreateCreateSample(ComponentIdentifier id) => new() { Component = id };

        protected override BoxColliderUpdate CreateUpdateSample(ComponentIdentifier id) => new() { Component = id };

        protected override BoxShape ReadShape(UnityEngine.BoxCollider collider) =>
            new() { Center = collider.center, Size = collider.size };

        protected override void WriteShapeChanges(bool has, in BoxShape p, in BoxShape c, UpdateSampleBuilder sample)
        {
            if (StateDiff.Changed(has, p.Center, c.Center))
                sample.Get().Center = c.Center.ToPayload();
            if (StateDiff.Changed(has, p.Size, c.Size))
                sample.Get().Size = c.Size.ToPayload();
        }
    }

    public struct SphereShape
    {
        public UnityEngine.Vector3 Center;
        public float Radius;
    }

    [Preserve]
    public class SphereColliderRecorderModule : ColliderRecorderModule<UnityEngine.SphereCollider, SphereShape,
        SphereColliderCreate, SphereColliderUpdate>
    {
        protected override SphereColliderCreate CreateCreateSample(ComponentIdentifier id) => new() { Component = id };

        protected override SphereColliderUpdate CreateUpdateSample(ComponentIdentifier id) => new() { Component = id };

        protected override SphereShape ReadShape(UnityEngine.SphereCollider collider) =>
            new() { Center = collider.center, Radius = collider.radius };

        protected override void WriteShapeChanges(bool has, in SphereShape p, in SphereShape c,
            UpdateSampleBuilder sample)
        {
            if (StateDiff.Changed(has, p.Center, c.Center))
                sample.Get().Center = c.Center.ToPayload();
            if (StateDiff.Changed(has, p.Radius, c.Radius))
                sample.Get().Radius = c.Radius;
        }
    }

    public struct CapsuleShape
    {
        public UnityEngine.Vector3 Center;
        public float Radius;
        public float Height;
        public int Direction;
    }

    [Preserve]
    public class CapsuleColliderRecorderModule : ColliderRecorderModule<UnityEngine.CapsuleCollider, CapsuleShape,
        CapsuleColliderCreate, CapsuleColliderUpdate>
    {
        protected override CapsuleColliderCreate CreateCreateSample(ComponentIdentifier id) => new() { Component = id };

        protected override CapsuleColliderUpdate CreateUpdateSample(ComponentIdentifier id) => new() { Component = id };

        protected override CapsuleShape ReadShape(UnityEngine.CapsuleCollider collider) => new()
        {
            Center = collider.center,
            Radius = collider.radius,
            Height = collider.height,
            Direction = collider.direction
        };

        protected override void WriteShapeChanges(bool has, in CapsuleShape p, in CapsuleShape c,
            UpdateSampleBuilder sample)
        {
            if (StateDiff.Changed(has, p.Center, c.Center))
                sample.Get().Center = c.Center.ToPayload();
            if (StateDiff.Changed(has, p.Radius, c.Radius))
                sample.Get().Radius = c.Radius;
            if (StateDiff.Changed(has, p.Height, c.Height))
                sample.Get().Height = c.Height;
            if (StateDiff.Changed(has, p.Direction, c.Direction))
                sample.Get().Direction = c.Direction;
        }
    }

    public struct MeshShape
    {
        public UnityEngine.Mesh SharedMesh;
        public bool Convex;
    }

    [Preserve]
    public class MeshColliderRecorderModule : ColliderRecorderModule<UnityEngine.MeshCollider, MeshShape,
        MeshColliderCreate, MeshColliderUpdate>
    {
        protected override MeshColliderCreate CreateCreateSample(ComponentIdentifier id) => new() { Component = id };

        protected override MeshColliderUpdate CreateUpdateSample(ComponentIdentifier id) => new() { Component = id };

        protected override MeshShape ReadShape(UnityEngine.MeshCollider collider) =>
            new() { SharedMesh = collider.sharedMesh, Convex = collider.convex };

        protected override void WriteShapeChanges(bool has, in MeshShape p, in MeshShape c, UpdateSampleBuilder sample)
        {
            if (StateDiff.Changed(has, p.SharedMesh, c.SharedMesh))
                sample.Get().SharedMesh = GetAssetIdentifierPayload(c.SharedMesh);
            if (StateDiff.Changed(has, p.Convex, c.Convex))
                sample.Get().Convex = c.Convex;
        }
    }

    public struct CharacterControllerShape
    {
        public UnityEngine.Vector3 Center;
        public float Radius;
        public float Height;
        public float SlopeLimit;
        public float StepOffset;
        public float SkinWidth;
        public float MinMoveDistance;
    }

    [Preserve]
    public class CharacterControllerRecorderModule : ColliderRecorderModule<UnityEngine.CharacterController,
        CharacterControllerShape, CharacterControllerCreate, CharacterControllerUpdate>
    {
        protected override CharacterControllerCreate CreateCreateSample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override CharacterControllerUpdate CreateUpdateSample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override CharacterControllerShape ReadShape(UnityEngine.CharacterController controller) => new()
        {
            Center = controller.center,
            Radius = controller.radius,
            Height = controller.height,
            SlopeLimit = controller.slopeLimit,
            StepOffset = controller.stepOffset,
            SkinWidth = controller.skinWidth,
            MinMoveDistance = controller.minMoveDistance
        };

        protected override void WriteShapeChanges(bool has, in CharacterControllerShape p,
            in CharacterControllerShape c, UpdateSampleBuilder sample)
        {
            if (StateDiff.Changed(has, p.Center, c.Center))
                sample.Get().Center = c.Center.ToPayload();
            if (StateDiff.Changed(has, p.Radius, c.Radius))
                sample.Get().Radius = c.Radius;
            if (StateDiff.Changed(has, p.Height, c.Height))
                sample.Get().Height = c.Height;
            if (StateDiff.Changed(has, p.SlopeLimit, c.SlopeLimit))
                sample.Get().SlopeLimit = c.SlopeLimit;
            if (StateDiff.Changed(has, p.StepOffset, c.StepOffset))
                sample.Get().StepOffset = c.StepOffset;
            if (StateDiff.Changed(has, p.SkinWidth, c.SkinWidth))
                sample.Get().SkinWidth = c.SkinWidth;
            if (StateDiff.Changed(has, p.MinMoveDistance, c.MinMoveDistance))
                sample.Get().MinMoveDistance = c.MinMoveDistance;
        }
    }
}
#endif
