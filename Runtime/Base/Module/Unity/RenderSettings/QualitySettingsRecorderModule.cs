using PLUME.Base.Hooks;
using PLUME.Core.Recorder;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Sample.Unity.Settings;
using UnityEngine;
using UnityEngine.Scripting;
using static PLUME.Core.Utils.SampleUtils;

namespace PLUME.Base.Module.Unity
{
    /// <summary>
    /// Records the quality level and the vertical sync, at the start, at keyframes and when the application changes
    /// them.
    /// </summary>
    [Preserve]
    public class QualitySettingsRecorderModule : FrameDataRecorderModule<NoFrameData>
    {
        private int _recordedLevel;
        private int _recordedVSyncCount;

        protected override void OnCreate(RecorderContext ctx)
        {
            base.OnCreate(ctx);
            Subscribe<System.Action>(
                h => RenderSettingsHooks.OnQualitySettingsChanged += h,
                h => RenderSettingsHooks.OnQualitySettingsChanged -= h,
                () =>
                {
                    if (ctx.IsRecordingWith(this))
                        RecordSettings(ctx);
                });
        }

        protected override void OnStartRecording(RecorderContext ctx)
        {
            base.OnStartRecording(ctx);
            _recordedLevel = -1;
            RecordSettings(ctx);
        }

        protected override void OnKeyframe(RecorderContext ctx)
        {
            base.OnKeyframe(ctx);
            _recordedLevel = -1;
            RecordSettings(ctx);
        }

        protected override NoFrameData CollectFrameData(FrameInfo frameInfo, RecorderContext ctx) => null;

        // Every quality setting notifies its changes: only the level and the vertical sync are recorded.
        private void RecordSettings(RecorderContext ctx)
        {
            var level = QualitySettings.GetQualityLevel();
            var vSyncCount = QualitySettings.vSyncCount;
            if (level == _recordedLevel && vSyncCount == _recordedVSyncCount)
                return;

            _recordedLevel = level;
            _recordedVSyncCount = vSyncCount;
            ctx.CurrentRecord.RecordTimestampedManagedSample(new QualitySettingsUpdate
            {
                Name = QualitySettings.names[level],
                Level = level,
                RenderPipelineAsset = GetAssetIdentifierPayload(QualitySettings.renderPipeline),
                VSyncCount = vSyncCount
            });
        }
    }
}
