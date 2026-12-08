using System;
using System.Collections.Generic;
using Google.Protobuf;

namespace PLUME.Base.Module.Unity.Common
{
    /// <summary>
    /// A module's samples of the current frame, per recorded object (one Unity object, whatever its identifier). The
    /// update of a destroyed object is dropped, and an object created and destroyed in the same frame leaves no sample:
    /// a reader never updates a destroyed object, nor creates an object that no recorded frame shows. Events, which
    /// happened, are kept.
    /// </summary>
    public sealed class FrameSamples<TKey, TCreate, TDestroy, TUpdate, TEvent>
        where TCreate : IMessage
        where TDestroy : IMessage
        where TUpdate : IMessage
        where TEvent : IMessage
    {
        private readonly Func<TKey, TUpdate> _createUpdate;
        private readonly Dictionary<TKey, TCreate> _creates = new();
        private readonly Dictionary<TKey, TDestroy> _destroys = new();
        private readonly Dictionary<TKey, TUpdate> _updates = new();
        private readonly List<TEvent> _events = new();

        // Destroyed in this frame, and not created again since.
        private readonly HashSet<TKey> _destroyed = new();

        public FrameSamples(Func<TKey, TUpdate> createUpdate)
        {
            _createUpdate = createUpdate;
        }

        public void Create(TKey key, TCreate sample)
        {
            _destroyed.Remove(key);
            _creates[key] = sample;
        }

        public void Destroy(TKey key, TDestroy sample)
        {
            _destroyed.Add(key);
            Discard(key);
            if (!_creates.Remove(key))
                _destroys[key] = sample;
        }

        /// <summary>Drops the update of a destroyed object whose lifecycle another module records.</summary>
        public void Discard(TKey key) => _updates.Remove(key);

        /// <summary>The object's update sample, created on first access.</summary>
        public TUpdate Update(TKey key)
        {
            if (!_updates.TryGetValue(key, out var sample))
            {
                sample = _createUpdate(key);
                _updates[key] = sample;
            }

            return sample;
        }

        public void Event(TEvent sample) => _events.Add(sample);

        public void CopyTo(ComponentFrameData<TCreate, TDestroy, TUpdate, TEvent> frameData)
        {
            // Updated after its destruction, whatever the order: dropped unless the object was created again.
            foreach (var key in _destroyed)
                _updates.Remove(key);

            frameData.AddCreateSamples(_creates.Values);
            frameData.AddDestroySamples(_destroys.Values);
            frameData.AddUpdateSamples(_updates.Values);
            frameData.AddEventSamples(_events);
        }

        public void Clear()
        {
            _creates.Clear();
            _destroys.Clear();
            _updates.Clear();
            _events.Clear();
            _destroyed.Clear();
        }
    }
}
