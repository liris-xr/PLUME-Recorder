using Google.Protobuf.WellKnownTypes;
using PLUME.Base.Module.Unity.Common;
using PLUME.Core.Recorder;
using PLUME.Sample.Unity;
using UnityEngine.Scripting;

namespace PLUME.Base.Module.Unity.Materials
{
    /// <summary>
    /// Records the property block of the renderers an animator animates: animated material properties are written to
    /// the block without any hook. The block is hashed while the animator animates, and recorded when its hash
    /// differs from the last recorded one. Blocks set by scripts are recorded by <see cref="MaterialRecorderModule"/>.
    /// </summary>
    [Preserve]
    public class AnimatedPropertyBlockRecorderModule : PolledComponentRecorderModule<UnityEngine.Renderer,
        AnimatedPropertyBlockRecorderModule.State, Empty, Empty, RendererPropertyBlockUpdate, Empty>
    {
        public struct State
        {
            public UnityEngine.Renderer Renderer;
            public int Hash;
        }

        private readonly PropertyBlockReader _propertyBlocks = new();

        protected override bool PollOnlyChanged => true;

        protected override bool TracksAnimators => true;

        protected override bool RecordLifecycle => false;

        protected override Empty CreateCreateSample(ComponentIdentifier id) => new();

        protected override Empty CreateDestroySample(ComponentIdentifier id) => new();

        protected override RendererPropertyBlockUpdate CreateUpdateSample(ComponentIdentifier id) => new();

        protected override void OnStopRecording(RecorderContext ctx)
        {
            base.OnStopRecording(ctx);
            _propertyBlocks.Clear();
        }

        protected override State ReadState(UnityEngine.Renderer renderer) =>
            new() { Renderer = renderer, Hash = _propertyBlocks.ReadHash(renderer) };

        // Fully, e.g. at a keyframe, an empty block is not recorded.
        protected override void WriteChanges(bool full, ref State r, in State c, UpdateSampleBuilder sample,
            RecorderContext ctx)
        {
            if (StateDiff.Take(full, ref r.Hash, c.Hash) && !(full && c.Hash == 0))
                sample.Get().MergeFrom(_propertyBlocks.Read(c.Renderer, -1, null, ctx));
        }
    }
}
