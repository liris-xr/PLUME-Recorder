using PLUME.Base.Hooks;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Sample.Unity.Settings;
using UnityEngine;
using UnityEngine.Scripting;
using static PLUME.Core.Utils.SampleUtils;

namespace PLUME.Base.Module.Unity
{
    /// <summary>Records the quality level, at the start, at keyframes and when the application changes it.</summary>
    [Preserve]
    public class QualitySettingsRecorderModule : FrameDataRecorderModule<NoFrameData>
    {
        private int _recordedLevel;

        protected override void OnCreate(RecorderContext ctx)
        {
            base.OnCreate(ctx);
            Subscribe<System.Action>(
                h => RenderSettingsHooks.OnQualitySettingsChanged += h,
                h => RenderSettingsHooks.OnQualitySettingsChanged -= h,
                () =>
                {
                    if (ctx.IsRecordingWith(this))
                        RecordLevel(ctx);
                });
        }

        protected override void OnStartRecording(RecorderContext ctx)
        {
            base.OnStartRecording(ctx);
            _recordedLevel = -1;
            RecordLevel(ctx);
        }

        protected override void OnKeyframe(RecorderContext ctx)
        {
            base.OnKeyframe(ctx);
            _recordedLevel = -1;
            RecordLevel(ctx);
        }

        protected override NoFrameData CollectFrameData(FrameInfo frameInfo, RecorderContext ctx) => null;

        // Every quality setting notifies its changes: only the level is recorded.
        private void RecordLevel(RecorderContext ctx)
        {
            var level = QualitySettings.GetQualityLevel();
            if (level == _recordedLevel)
                return;

            _recordedLevel = level;
            ctx.CurrentRecord.RecordTimestampedManagedSample(new QualitySettingsUpdate
            {
                Name = QualitySettings.names[level],
                Level = level,
                RenderPipelineAsset = GetAssetIdentifierPayload(QualitySettings.renderPipeline)
            });
        }
    }
}
