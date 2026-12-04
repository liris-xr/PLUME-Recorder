using System.Collections.Generic;
using PLUME.Core.Recorder.Module.Frame;
using PLUME.Sample.Unity;

namespace PLUME.Base.Module.Unity.Timing
{
    public class TimeFrameData : PooledFrameData<TimeFrameData>
    {
        public static readonly FrameDataPool<TimeFrameData> Pool = new();

        // Reused with the pooled frame data: its repeated fields keep their capacity between frames.
        private readonly TimeUpdate _timeUpdateSample = new();

        public void Set(List<float> deltaTimes, List<float> unscaledDeltaTimes, float? timeScale, float? fixedDeltaTime,
            int? targetFrameRate)
        {
            _timeUpdateSample.DeltaTimes.Add(deltaTimes);
            _timeUpdateSample.UnscaledDeltaTimes.Add(unscaledDeltaTimes);

            if (timeScale.HasValue)
                _timeUpdateSample.TimeScale = timeScale.Value;
            if (fixedDeltaTime.HasValue)
                _timeUpdateSample.FixedDeltaTime = fixedDeltaTime.Value;
            if (targetFrameRate.HasValue)
                _timeUpdateSample.TargetFrameRate = targetFrameRate.Value;
        }

        public override void Serialize(FrameDataWriter frameDataWriter)
        {
            frameDataWriter.Updates.WriteManaged(_timeUpdateSample);
        }

        public override void Clear()
        {
            _timeUpdateSample.DeltaTimes.Clear();
            _timeUpdateSample.UnscaledDeltaTimes.Clear();
            _timeUpdateSample.ClearTimeScale();
            _timeUpdateSample.ClearFixedDeltaTime();
            _timeUpdateSample.ClearTargetFrameRate();
        }
    }
}
