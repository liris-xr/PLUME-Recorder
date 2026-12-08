#if PHYSICS_ENABLED
using Google.Protobuf;
using Google.Protobuf.WellKnownTypes;
using PLUME.Base.Module.Unity.Common;
using PLUME.Core.Recorder;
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

        protected abstract void WriteShapeChanges(bool full, ref TShape r, in TShape c, UpdateSampleBuilder sample,
            RecorderContext ctx);

        protected override ColliderDestroy CreateDestroySample(ComponentIdentifier id) => new() { Component = id };

        protected sealed override ColliderState<TShape> ReadState(TC collider) => new()
        {
            Enabled = collider.enabled,
            IsTrigger = collider.isTrigger,
            Material = collider.sharedMaterial,
            ContactOffset = collider.contactOffset,
            Shape = ReadShape(collider)
        };

        protected sealed override void WriteChanges(bool full, ref ColliderState<TShape> r, in ColliderState<TShape> c,
            UpdateSampleBuilder sample, RecorderContext ctx)
        {
            if (StateDiff.Take(full, ref r.Enabled, c.Enabled))
                GetProperties(sample).Enabled = c.Enabled;
            if (StateDiff.Take(full, ref r.IsTrigger, c.IsTrigger))
                GetProperties(sample).IsTrigger = c.IsTrigger;
            if (StateDiff.Take(full, ref r.Material, c.Material))
                GetProperties(sample).Material = ctx.GetAssetIdentifierPayload(c.Material);
            if (StateDiff.Take(full, ref r.ContactOffset, c.ContactOffset))
                GetProperties(sample).ContactOffset = c.ContactOffset;

            WriteShapeChanges(full, ref r.Shape, c.Shape, sample, ctx);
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

        protected override void WriteShapeChanges(bool full, ref BoxShape r, in BoxShape c, UpdateSampleBuilder sample,
            RecorderContext ctx)
        {
            if (StateDiff.Take(full, ref r.Center, c.Center))
                sample.Get().Center = c.Center.ToPayload();
            if (StateDiff.Take(full, ref r.Size, c.Size))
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

        protected override void WriteShapeChanges(bool full, ref SphereShape r, in SphereShape c,
            UpdateSampleBuilder sample, RecorderContext ctx)
        {
            if (StateDiff.Take(full, ref r.Center, c.Center))
                sample.Get().Center = c.Center.ToPayload();
            if (StateDiff.Take(full, ref r.Radius, c.Radius))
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

        protected override void WriteShapeChanges(bool full, ref CapsuleShape r, in CapsuleShape c,
            UpdateSampleBuilder sample, RecorderContext ctx)
        {
            if (StateDiff.Take(full, ref r.Center, c.Center))
                sample.Get().Center = c.Center.ToPayload();
            if (StateDiff.Take(full, ref r.Radius, c.Radius))
                sample.Get().Radius = c.Radius;
            if (StateDiff.Take(full, ref r.Height, c.Height))
                sample.Get().Height = c.Height;
            if (StateDiff.Take(full, ref r.Direction, c.Direction))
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

        protected override void WriteShapeChanges(bool full, ref MeshShape r, in MeshShape c,
            UpdateSampleBuilder sample, RecorderContext ctx)
        {
            if (StateDiff.Take(full, ref r.SharedMesh, c.SharedMesh))
                sample.Get().SharedMesh = ctx.GetAssetIdentifierPayload(c.SharedMesh);
            if (StateDiff.Take(full, ref r.Convex, c.Convex))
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

        protected override void WriteShapeChanges(bool full, ref CharacterControllerShape r,
            in CharacterControllerShape c, UpdateSampleBuilder sample, RecorderContext ctx)
        {
            if (StateDiff.Take(full, ref r.Center, c.Center))
                sample.Get().Center = c.Center.ToPayload();
            if (StateDiff.Take(full, ref r.Radius, c.Radius))
                sample.Get().Radius = c.Radius;
            if (StateDiff.Take(full, ref r.Height, c.Height))
                sample.Get().Height = c.Height;
            if (StateDiff.Take(full, ref r.SlopeLimit, c.SlopeLimit))
                sample.Get().SlopeLimit = c.SlopeLimit;
            if (StateDiff.Take(full, ref r.StepOffset, c.StepOffset))
                sample.Get().StepOffset = c.StepOffset;
            if (StateDiff.Take(full, ref r.SkinWidth, c.SkinWidth))
                sample.Get().SkinWidth = c.SkinWidth;
            if (StateDiff.Take(full, ref r.MinMoveDistance, c.MinMoveDistance))
                sample.Get().MinMoveDistance = c.MinMoveDistance;
        }
    }
}
#endif
