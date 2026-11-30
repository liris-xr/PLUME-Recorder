using System.Collections.Generic;

namespace PLUME.Core.Recorder.Module.Frame
{
    public readonly struct FrameInfo
    {
        public readonly ulong Timestamp;
        public readonly int FrameNumber;

        // Holds the creation and full state of every recorded object, for readers to start from.
        public readonly bool IsKeyframe;

        public FrameInfo(ulong timestamp, int frameNumber, bool isKeyframe = false)
        {
            Timestamp = timestamp;
            FrameNumber = frameNumber;
            IsKeyframe = isKeyframe;
        }
    }

    public class FrameInfoComparer : IComparer<FrameInfo>, IEqualityComparer<FrameInfo>
    {
        public static FrameInfoComparer Instance { get; } = new();

        public int Compare(FrameInfo x, FrameInfo y)
        {
            return x.FrameNumber.CompareTo(y.FrameNumber);
        }

        public bool Equals(FrameInfo x, FrameInfo y)
        {
            return x.FrameNumber == y.FrameNumber;
        }

        public int GetHashCode(FrameInfo obj)
        {
            return obj.FrameNumber;
        }
    }
}