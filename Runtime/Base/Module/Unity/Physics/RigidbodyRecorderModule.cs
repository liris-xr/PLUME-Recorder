#if PHYSICS_ENABLED
using Google.Protobuf.WellKnownTypes;
using PLUME.Base.Module.Unity.Common;
using PLUME.Core.Recorder;
using PLUME.Sample.Unity;
using UnityEngine;
using UnityEngine.Scripting;

namespace PLUME.Base.Module.Unity.Physics
{
    /// <summary>Records the rigidbody settings. Its motion is recorded by its transform.</summary>
    [Preserve]
    public class RigidbodyRecorderModule : PolledComponentRecorderModule<Rigidbody, RigidbodyRecorderModule.State,
        RigidbodyCreate, RigidbodyDestroy, RigidbodyUpdate, Empty>
    {
        public struct State
        {
            public float Mass;
            public float Drag;
            public float AngularDrag;
            public bool UseGravity;
            public bool IsKinematic;
            public bool DetectCollisions;
            public RigidbodyConstraints Constraints;
            public RigidbodyInterpolation Interpolation;
            public CollisionDetectionMode CollisionDetectionMode;
        }

        protected override bool PollOnlyChanged => true;

        protected override RigidbodyCreate CreateCreateSample(ComponentIdentifier id) => new() { Component = id };

        protected override RigidbodyDestroy CreateDestroySample(ComponentIdentifier id) => new() { Component = id };

        protected override RigidbodyUpdate CreateUpdateSample(ComponentIdentifier id) => new() { Component = id };

        protected override State ReadState(Rigidbody rigidbody) => new()
        {
            Mass = rigidbody.mass,
#if UNITY_6000_0_OR_NEWER
            Drag = rigidbody.linearDamping,
            AngularDrag = rigidbody.angularDamping,
#else
            Drag = rigidbody.drag,
            AngularDrag = rigidbody.angularDrag,
#endif
            UseGravity = rigidbody.useGravity,
            IsKinematic = rigidbody.isKinematic,
            DetectCollisions = rigidbody.detectCollisions,
            Constraints = rigidbody.constraints,
            Interpolation = rigidbody.interpolation,
            CollisionDetectionMode = rigidbody.collisionDetectionMode
        };

        protected override void WriteChanges(bool full, ref State r, in State c, UpdateSampleBuilder sample,
            RecorderContext ctx)
        {
            if (StateDiff.Take(full, ref r.Mass, c.Mass))
                sample.Get().Mass = c.Mass;
            if (StateDiff.Take(full, ref r.Drag, c.Drag))
                sample.Get().Drag = c.Drag;
            if (StateDiff.Take(full, ref r.AngularDrag, c.AngularDrag))
                sample.Get().AngularDrag = c.AngularDrag;
            if (StateDiff.Take(full, ref r.UseGravity, c.UseGravity))
                sample.Get().UseGravity = c.UseGravity;
            if (StateDiff.Take(full, ref r.IsKinematic, c.IsKinematic))
                sample.Get().IsKinematic = c.IsKinematic;
            if (StateDiff.Take(full, ref r.DetectCollisions, c.DetectCollisions))
                sample.Get().DetectCollisions = c.DetectCollisions;
            if (StateDiff.Take(full, ref r.Constraints, c.Constraints))
                sample.Get().Constraints = (int)c.Constraints;
            if (StateDiff.Take(full, ref r.Interpolation, c.Interpolation))
                sample.Get().Interpolation = (int)c.Interpolation;
            if (StateDiff.Take(full, ref r.CollisionDetectionMode, c.CollisionDetectionMode))
                sample.Get().CollisionDetectionMode = (int)c.CollisionDetectionMode;
        }
    }
}
#endif
