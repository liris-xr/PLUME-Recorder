using System.IO;
using K4os.Compression.LZ4;
using K4os.Compression.LZ4.Internal;
using K4os.Compression.LZ4.Streams;
using UnityEngine;

namespace PLUME.Core.Recorder.Writer
{
    /// <summary>The compression of each keyframe segment of a record: an LZ4 frame.</summary>
    internal static class SegmentCodec
    {
        // Process-wide LZ4 settings, set once before any segment is written or read.
        static SegmentCodec()
        {
            PinnedMemory.MaxPooledSize = 0;
            LZ4Codec.Enforce32 = Application.platform is RuntimePlatform.Android or RuntimePlatform.IPhonePlayer
                or RuntimePlatform.EmbeddedLinuxArm32 or RuntimePlatform.QNXArm32;
        }

        internal static Stream Encode(Stream file) => LZ4Stream.Encode(file, LZ4Level.L00_FAST, leaveOpen: true);

        internal static Stream Decode(Stream file) => LZ4Stream.Decode(file, leaveOpen: true);
    }
}
