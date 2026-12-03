using System;
using System.IO;
using UnityEngine;

namespace PLUME.Core.Settings
{
    [Serializable]
    public sealed class FrameRecorderModuleSettings : RecorderModuleSettings
    {
        public float UpdateRate => updateRate;

        public float KeyframeInterval => keyframeInterval;

        public float MaxKeyframeShare => maxKeyframeShare;

        [SerializeField]
        [Tooltip("Maximum number of frames per second that the Unity frame recorder captures, 0 to capture every frame.")]
        internal float updateRate = 140;

        [SerializeField]
        [Tooltip("Seconds between two keyframes, from which a record can be read without reading what precedes " +
                 "(seeking), 0 for none. Each keyframe records the full state of every object.")]
        internal float keyframeInterval = 10;

        [SerializeField]
        [Range(0.01f, 1)]
        [Tooltip("Largest share of the record file that keyframes take: past the keyframe interval, the next keyframe " +
                 "waits until the data recorded since the last one is large enough. A scene changing little gets " +
                 "keyframes less often, which decode as fast, there being as little to replay after them.")]
        internal float maxKeyframeShare = 0.1f;

        public override void OnValidate()
        {
            if (updateRate < 0)
            {
                Debug.LogWarning("Update rate cannot be negative. Setting to 0.");
                updateRate = 0;
            }

            if (keyframeInterval < 0)
            {
                Debug.LogWarning("Keyframe interval cannot be negative. Setting to 0.");
                keyframeInterval = 0;
            }

            if (maxKeyframeShare is <= 0 or > 1)
            {
                Debug.LogWarning("Maximum keyframe share must be in ]0, 1]. Setting to 0.1.");
                maxKeyframeShare = 0.1f;
            }
        }

        internal override string GetSettingsFileName()
        {
            return "FrameRecorderModuleSettings";
        }

        internal override string GetSettingsWindowPath()
        {
            return Path.Join(base.GetSettingsWindowPath(), "Frame Recorder");
        }
    }
}