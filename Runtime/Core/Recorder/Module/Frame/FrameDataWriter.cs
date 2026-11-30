using System;
using Unity.Collections;

namespace PLUME.Core.Recorder.Module.Frame
{
    /// <summary>
    /// Writes a frame's samples in phases, whatever the order in which modules write them: destroys, creates, updates,
    /// then events. A reader applying them in order destroys an object before creating one with the same identifier
    /// (e.g. on a scene reload), and creates objects before updating them.
    /// </summary>
    public readonly struct FrameDataWriter : IDisposable
    {
        public readonly FrameDataSection Destroys;
        public readonly FrameDataSection Creates;
        public readonly FrameDataSection Updates;
        public readonly FrameDataSection Events;

        public FrameDataWriter(Allocator allocator)
        {
            Destroys = new FrameDataSection(new NativeList<byte>(allocator));
            Creates = new FrameDataSection(new NativeList<byte>(allocator));
            Updates = new FrameDataSection(new NativeList<byte>(allocator));
            Events = new FrameDataSection(new NativeList<byte>(allocator));
        }

        public void CopyTo(NativeList<byte> frameData)
        {
            Destroys.CopyTo(frameData);
            Creates.CopyTo(frameData);
            Updates.CopyTo(frameData);
            Events.CopyTo(frameData);
        }

        public void Clear()
        {
            Destroys.Clear();
            Creates.Clear();
            Updates.Clear();
            Events.Clear();
        }

        public void Dispose()
        {
            Destroys.Dispose();
            Creates.Dispose();
            Updates.Dispose();
            Events.Dispose();
        }
    }
}
