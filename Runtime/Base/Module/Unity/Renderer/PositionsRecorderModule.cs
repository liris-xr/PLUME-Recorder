using System;
using PLUME.Core.Object.SafeRef;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Sample.ProtoBurst.Unity;
using Unity.Collections;
using UnityEngine;
using static PLUME.Core.Utils.SampleUtils;

namespace PLUME.Base.Module.Unity.Renderer
{
    /// <summary>
    /// Records a component's positions (line or trail points) by polling every recorded component once per frame on a
    /// dedicated, allocation-free stream.
    /// <para>
    /// A component only emits an update when its position count changes or one of its positions moved by more than
    /// <see cref="PositionThreshold"/> on any axis since the last recorded positions. Positions are read into a reused
    /// native buffer and compared against a reused per-component array, so steady state does no managed allocation;
    /// native buffers are only allocated in frames where at least one component changed.
    /// </para>
    /// </summary>
    public abstract class PositionsRecorderModule<TC> : ComponentRecorderModule<TC, PositionsFrameData>
        where TC : Component
    {
        /// <summary>Per-axis change, in the positions' space units (usually meters), below which a move is ignored.</summary>
        public const float PositionThreshold = 1e-4f;

        // Last recorded positions per component. Allocated when the component is first polled and only reallocated
        // when its position count changes, so a component moving every frame with a fixed count allocates nothing.
        private readonly RecordedObjectStates<Vector3[]> _previousPositions;

        // Scratch buffer receiving the positions, grown to the largest position count seen.
        private NativeArray<Vector3> _scratch;

        protected PositionsRecorderModule()
        {
            _previousPositions = CreateObjectStates<Vector3[]>();
        }

        protected abstract FixedString128Bytes TypeUrl { get; }

        protected abstract int GetPositionCount(TC component);

        protected abstract void GetPositions(TC component, NativeArray<Vector3> positions);

        protected override void OnDestroy(RecorderContext ctx)
        {
            base.OnDestroy(ctx);

            if (_scratch.IsCreated)
                _scratch.Dispose();
        }

        protected override void OnObjectMarkedCreated(IComponentSafeRef<TC> objSafeRef, RecorderContext ctx)
        {
            base.OnObjectMarkedCreated(objSafeRef, ctx);

            // Force a full record in the creation frame, even if an instance id was reused.
            if (TryGetRecordedObjectIndex(objSafeRef.Identifier, out var index))
                _previousPositions.Reset(index);
        }

        protected override PositionsFrameData CollectFrameData(FrameInfo frameInfo, RecorderContext ctx)
        {
            var recorded = RecordedComponents;

            // Allocated lazily on the first changed component so that a frame in which nothing moves does no
            // allocation at all. Left un-created otherwise; the frame data handles un-created lists.
            var updateSamples = default(NativeList<PositionsUpdate>);
            var positions = default(NativeList<Vector3>);

            for (var r = 0; r < recorded.Count; r++)
            {
                // Recorded destroyed in this frame: no update after its destruction.
                if (IsStoppingRecordingObject(recorded[r].Identifier))
                    continue;

                try
                {
                    var objSafeRef = recorded[r];
                    var component = objSafeRef.Component;

                    if (component == null)
                        continue;

                    var count = GetPositionCount(component);
                    EnsureScratchCapacity(count);

                    if (count > 0)
                        GetPositions(component, _scratch);

                    var hasPrevious = _previousPositions.TryGet(r, out var previous);
                    var changed = !hasPrevious || previous.Length != count;

                    // Compare against the last recorded positions without touching the baseline, so a slow drift still
                    // accumulates past the threshold and is eventually recorded.
                    if (!changed)
                    {
                        for (var i = 0; i < count; i++)
                        {
                            var a = _scratch[i];
                            var b = previous[i];

                            if (Math.Abs(a.x - b.x) > PositionThreshold ||
                                Math.Abs(a.y - b.y) > PositionThreshold ||
                                Math.Abs(a.z - b.z) > PositionThreshold)
                            {
                                changed = true;
                                break;
                            }
                        }
                    }

                    if (!changed)
                        continue;

                    if (!hasPrevious || previous.Length != count)
                    {
                        previous = new Vector3[count];
                        _previousPositions.Set(r, previous);
                    }

                    if (!positions.IsCreated)
                    {
                        // First change this frame: allocate the shared buffers now (and only now).
                        updateSamples = new NativeList<PositionsUpdate>(recorded.Count - r, Allocator.Persistent);
                        positions = new NativeList<Vector3>(count, Allocator.Persistent);
                    }

                    // Record the current positions and advance the baseline to them.
                    var offset = positions.Length;

                    if (count > 0)
                    {
                        var current = _scratch.GetSubArray(0, count);
                        positions.AddRange(current);
                        NativeArray<Vector3>.Copy(current, 0, previous, 0, count);
                    }

                    updateSamples.Add(new PositionsUpdate
                    {
                        Component = new ComponentId(GetComponentIdentifierPayload(objSafeRef).Id),
                        PositionsOffset = offset,
                        PositionsCount = count
                    });
                }
                catch (Exception e)
                {
                    StopRecordingFailedObject(recorded[r], nameof(CollectFrameData), e, ctx);
                }
            }

            return new PositionsFrameData(TypeUrl, updateSamples, positions);
        }

        private void EnsureScratchCapacity(int count)
        {
            if (_scratch.IsCreated && _scratch.Length >= count)
                return;

            // Grow geometrically so a component whose count creeps up does not reallocate every frame.
            var capacity = Math.Max(64, Math.Max(count, _scratch.IsCreated ? _scratch.Length * 2 : 0));

            if (_scratch.IsCreated)
                _scratch.Dispose();

            _scratch = new NativeArray<Vector3>(capacity, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
        }
    }
}
