using System.Collections.Generic;

namespace PLUME.Core.Recorder.Module.Frame
{
    public readonly struct FrameInfo
    {
        public readonly ulong Timestamp;
        public readonly int FrameNumber;

        // Holds the creation and full state of every recorded object, for readers to start from.
        public readonly bool IsKeyframe;

        // A keyframe holding nothing but that state, recorded just after the frame of the same number.
        public readonly bool IsSnapshot;

        public FrameInfo(ulong timestamp, int frameNumber, bool isKeyframe = false, bool isSnapshot = false)
        {
            Timestamp = timestamp;
            FrameNumber = frameNumber;
            IsKeyframe = isKeyframe;
            IsSnapshot = isSnapshot;
        }
    }

    public class FrameInfoComparer : IComparer<FrameInfo>, IEqualityComparer<FrameInfo>
    {
        public static FrameInfoComparer Instance { get; } = new();

        // A snapshot comes after the frame of the same number.
        public int Compare(FrameInfo x, FrameInfo y)
        {
            var byNumber = x.FrameNumber.CompareTo(y.FrameNumber);
            return byNumber != 0 ? byNumber : x.IsSnapshot.CompareTo(y.IsSnapshot);
        }

        public bool Equals(FrameInfo x, FrameInfo y)
        {
            return x.FrameNumber == y.FrameNumber && x.IsSnapshot == y.IsSnapshot;
        }

        public int GetHashCode(FrameInfo obj)
        {
            return obj.FrameNumber * 2 + (obj.IsSnapshot ? 1 : 0);
        }
    }
}