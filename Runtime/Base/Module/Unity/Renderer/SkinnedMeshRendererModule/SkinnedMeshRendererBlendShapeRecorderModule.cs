using System;
using PLUME.Base.Settings;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Sample.ProtoBurst.Unity;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Scripting;
using static PLUME.Core.Utils.SampleUtils;
using SkinnedMeshRendererSafeRef = PLUME.Core.Object.SafeRef.IComponentSafeRef<UnityEngine.SkinnedMeshRenderer>;

namespace PLUME.Base.Module.Unity.Renderer.SkinnedMeshRendererModule
{
    /// <summary>
    /// Records skinned mesh renderer blend shape weights by polling every recorded renderer once per frame on a
    /// dedicated, allocation-free stream (decoupled from <see cref="PLUME.Sample.Unity.SkinnedMeshRendererUpdate"/>).
    /// Polling (rather than relying on the <c>SkinnedMeshRenderer.SetBlendShapeWeight</c> hook) is required because
    /// an <see cref="Animator"/> writes blend shape weights internally through the playable-graph binding, bypassing
    /// the managed setter and its hook entirely.
    /// <para>
    /// Each frame the current weights are compared against the last recorded weights: a renderer only emits a
    /// <see cref="SkinnedMeshRendererBlendShapeUpdate"/> when at least one
    /// weight moved by more than <see cref="SkinnedMeshRendererBlendShapeRecorderModuleSettings.WeightThreshold"/>
    /// (or on its first recorded frame, or when its mesh's blend shape count changes). The reused buffers make the
    /// steady state allocation-free, so a face rig animating every frame produces no managed GC allocation.
    /// </para>
    /// </summary>
    [Preserve]
    public class SkinnedMeshRendererBlendShapeRecorderModule :
        ComponentRecorderModule<SkinnedMeshRenderer, SkinnedMeshRendererBlendShapeFrameData>
    {
        // Last recorded weights per renderer, reused every frame: no managed allocation in steady state.
        private readonly RecordedObjectStates<float[]> _previousWeights;

        // The weights of the renderer being polled, each read once.
        private float[] _weights = Array.Empty<float>();

        public SkinnedMeshRendererBlendShapeRecorderModule()
        {
            _previousWeights = CreateObjectStates<float[]>();
        }

        private float _weightThreshold;

        protected override void OnCreate(RecorderContext ctx)
        {
            base.OnCreate(ctx);
            var settings = ctx.SettingsProvider.GetOrCreate<SkinnedMeshRendererBlendShapeRecorderModuleSettings>();
            _weightThreshold = settings.WeightThreshold;
        }

        // Recorded in full at the next poll, e.g. at a keyframe.
        protected override void OnObjectMarkedCreated(SkinnedMeshRendererSafeRef objSafeRef, RecorderContext ctx)
        {
            base.OnObjectMarkedCreated(objSafeRef, ctx);
            if (TryGetRecordedObjectIndex(objSafeRef.Identifier, out var index))
                _previousWeights.Reset(index);
        }

        protected override SkinnedMeshRendererBlendShapeFrameData CollectFrameData(FrameInfo frameInfo,
            RecorderContext ctx)
        {
            var recorded = RecordedComponents;

            // Created on the first change: a frame where nothing moves, as an idle avatar, allocates nothing.
            var updateSamples = default(NativeList<SkinnedMeshRendererBlendShapeUpdate>);
            var weights = default(NativeList<float>);

            for (var r = 0; r < recorded.Count; r++)
            {
                // Recorded destroyed in this frame: no update after its destruction.
                if (IsStoppingRecordingObject(recorded[r].Identifier))
                    continue;

                try
                {
                    var objSafeRef = recorded[r];

                    var skinnedMeshRenderer = objSafeRef.Component;

                    if (skinnedMeshRenderer == null)
                        continue;

                    var sharedMesh = skinnedMeshRenderer.sharedMesh;

                    if (sharedMesh == null)
                        continue;

                    var count = sharedMesh.blendShapeCount;

                    if (count <= 0)
                        continue;

                    // Newly recorded, or its mesh swapped: recorded in full.
                    if (_weights.Length < count)
                        _weights = new float[count];
                    for (var i = 0; i < count; i++)
                        _weights[i] = skinnedMeshRenderer.GetBlendShapeWeight(i);

                    var hasPrevious = _previousWeights.TryGet(r, out var previous);
                    var changed = !hasPrevious || previous.Length != count;

                    if (changed)
                    {
                        previous = new float[count];
                        _previousWeights.Set(r, previous);
                    }

                    // Compared with the last recorded weights: a drift slower than the threshold still gets recorded.
                    if (!changed)
                    {
                        for (var i = 0; i < count; i++)
                        {
                            if (Math.Abs(_weights[i] - previous[i]) > _weightThreshold)
                            {
                                changed = true;
                                break;
                            }
                        }
                    }

                    if (!changed)
                        continue;

                    if (!weights.IsCreated)
                    {
                        updateSamples =
                            new NativeList<SkinnedMeshRendererBlendShapeUpdate>(recorded.Count - r, Allocator.Persistent);
                        // The weights of every changed renderer back to back, which the samples index.
                        weights = new NativeList<float>(Allocator.Persistent);
                    }

                    var offset = weights.Length;
                    for (var i = 0; i < count; i++)
                    {
                        previous[i] = _weights[i];
                        weights.Add(_weights[i]);
                    }

                    updateSamples.Add(new SkinnedMeshRendererBlendShapeUpdate
                    {
                        Component = new ComponentId(GetComponentIdentifierPayload(objSafeRef).Id),
                        WeightsOffset = offset,
                        WeightsCount = count
                    });
                }
                catch (Exception e)
                {
                    StopRecordingFailedObject(recorded[r], nameof(CollectFrameData), e, ctx);
                }
            }

            return new SkinnedMeshRendererBlendShapeFrameData(updateSamples, weights);
        }
    }
}
