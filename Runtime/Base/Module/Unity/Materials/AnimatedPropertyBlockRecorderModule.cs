using Google.Protobuf.WellKnownTypes;
using PLUME.Base.Module.Unity.Common;
using PLUME.Core.Recorder;
using PLUME.Sample.Unity;
using UnityEngine.Scripting;

namespace PLUME.Base.Module.Unity.Materials
{
    /// <summary>
    /// Records the property block of the renderers an animator animates: animated material properties are written to
    /// the block without any hook. The block is read while the animator animates, and recorded when it differs from
    /// the last recorded one. Blocks set by scripts are recorded by <see cref="MaterialRecorderModule"/>.
    /// </summary>
    [Preserve]
    public class AnimatedPropertyBlockRecorderModule : PolledComponentRecorderModule<UnityEngine.Renderer,
        AnimatedPropertyBlockRecorderModule.State, Empty, Empty, RendererPropertyBlockUpdate, Empty>
    {
        public struct State
        {
            // Null when not read.
            public RendererPropertyBlockUpdate Block;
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

        // Only animated renderers are read: a block set by a script is recorded when set.
        protected override State ReadState(UnityEngine.Renderer renderer) =>
            new() { Block = IsAnimated ? _propertyBlocks.Read(renderer, -1, null) : null };

        protected override void WriteChanges(bool full, ref State r, in State c, UpdateSampleBuilder sample)
        {
            if (c.Block == null || c.Block.Equals(r.Block) || r.Block == null && c.Block.Properties.Count == 0)
                return;

            r.Block = c.Block;
            sample.Get().MergeFrom(c.Block);
        }
    }
}
