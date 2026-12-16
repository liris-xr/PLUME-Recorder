using System.Collections.Generic;

namespace PLUME.Core.Recorder.Module.Frame
{
    /// <summary>
    /// The objects a module records, each with its index in the module's <see cref="RecordedObjectStates{T}"/>. The
    /// objects being stopped are left out: nothing is recorded of an object after its destruction. Objects started while
    /// enumerating are enumerated too.
    /// </summary>
    public readonly struct RecordedObjectsView<TObjectSafeRef>
    {
        private readonly List<TObjectSafeRef> _objects;
        private readonly RecordedObjectStates<bool> _stopping;

        internal RecordedObjectsView(List<TObjectSafeRef> objects, RecordedObjectStates<bool> stopping)
        {
            _objects = objects;
            _stopping = stopping;
        }

        /// <summary>The number of recorded objects, the ones being stopped included.</summary>
        public int Count => _objects.Count;

        /// <summary>The object at an index of the object states, being stopped or not: for states kept aligned with
        /// them, e.g. read by a job.</summary>
        public TObjectSafeRef this[int index] => _objects[index];

        public Enumerator GetEnumerator() => new(_objects, _stopping);

        public struct Enumerator
        {
            private readonly List<TObjectSafeRef> _objects;
            private readonly RecordedObjectStates<bool> _stopping;
            private int _index;

            internal Enumerator(List<TObjectSafeRef> objects, RecordedObjectStates<bool> stopping)
            {
                _objects = objects;
                _stopping = stopping;
                _index = -1;
            }

            public (int Index, TObjectSafeRef SafeRef) Current => (_index, _objects[_index]);

            public bool MoveNext()
            {
                while (++_index < _objects.Count)
                {
                    if (!_stopping[_index])
                        return true;
                }

                return false;
            }
        }
    }
}
