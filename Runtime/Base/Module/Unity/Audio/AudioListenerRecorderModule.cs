using PLUME.Base.Module.Unity.Common;
using PLUME.Core.Recorder;
using PLUME.Sample.Unity;
using UnityEngine;
using UnityEngine.Scripting;
using static PLUME.Core.Utils.SampleUtils;
using AudioVelocityUpdateMode = UnityEngine.AudioVelocityUpdateMode;
using Empty = Google.Protobuf.WellKnownTypes.Empty;

namespace PLUME.Base.Module.Unity.Audio
{
    /// <summary>
    /// Records the audio listeners: which one is enabled, i.e. where the audio is heard from. Polled every frame: their
    /// velocity update mode changes without notification, and there is usually a single one.
    /// </summary>
    [Preserve]
    public class AudioListenerRecorderModule : PolledComponentRecorderModule<AudioListener,
        AudioListenerRecorderModule.State, AudioListenerCreate, AudioListenerDestroy, AudioListenerUpdate,
        Empty>
    {
        public struct State
        {
            public bool Enabled;
            public AudioVelocityUpdateMode VelocityUpdateMode;
        }

        protected override AudioListenerCreate CreateCreateSample(ComponentIdentifier id) => new() { Component = id };

        protected override AudioListenerDestroy CreateDestroySample(ComponentIdentifier id) =>
            new() { Component = id };

        protected override AudioListenerUpdate CreateUpdateSample(ComponentIdentifier id) => new() { Component = id };

        protected override State ReadState(AudioListener listener) => new()
        {
            Enabled = listener.enabled,
            VelocityUpdateMode = listener.velocityUpdateMode
        };

        protected override void WriteChanges(bool full, ref State r, in State c, UpdateSampleBuilder sample,
            RecorderContext ctx)
        {
            if (StateDiff.Take(full, ref r.Enabled, c.Enabled))
                sample.Get().Enabled = c.Enabled;
            if (StateDiff.Take(full, ref r.VelocityUpdateMode, c.VelocityUpdateMode))
                sample.Get().VelocityUpdateMode = c.VelocityUpdateMode.ToPayload();
        }
    }
}
