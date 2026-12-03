using System;
using ProtoBurst.Packages.ProtoBurst.Runtime;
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

        /// <param name="allocator">Not <see cref="Allocator.Temp"/>: batch jobs write into the sections.</param>
        public FrameDataWriter(Allocator allocator)
        {
            Destroys = new FrameDataSection(new NativeList<byte>(allocator));
            Creates = new FrameDataSection(new NativeList<byte>(allocator));
            Updates = new FrameDataSection(new NativeList<byte>(allocator));
            Events = new FrameDataSection(new NativeList<byte>(allocator));
        }

        internal int Length => Destroys.Length + Creates.Length + Updates.Length + Events.Length;

        internal void WriteTo(ref BufferWriter bufferWriter)
        {
            Destroys.WriteTo(ref bufferWriter);
            Creates.WriteTo(ref bufferWriter);
            Updates.WriteTo(ref bufferWriter);
            Events.WriteTo(ref bufferWriter);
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
