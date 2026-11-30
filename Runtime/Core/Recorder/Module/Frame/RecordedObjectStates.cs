using System;

namespace PLUME.Core.Recorder.Module.Frame
{
    /// <summary>
    /// A module's state for each recorded object, stored at the object's index in the recorded objects list. Modules
    /// polling every recorded object each frame read and write it by that index, without any lookup. Kept in sync by
    /// <see cref="ObjectRecorderModule{TObjectIdentifier,TObjectSafeRef,TFrameData}"/>: an unset state is added for
    /// each recorded object and moved with it when another one is removed.
    /// </summary>
    public sealed class RecordedObjectStates<T> : IRecordedObjectStates
    {
        private T[] _states = new T[64];
        private bool[] _isSet = new bool[64];
        private int _count;

        /// <summary>The state of the recorded object at <paramref name="index"/>, by reference.</summary>
        public ref T this[int index]
        {
            get
            {
                CheckIndex(index);
                return ref _states[index];
            }
        }

        /// <summary>Gets the state of the recorded object at <paramref name="index"/>, if it was set.</summary>
        public bool TryGet(int index, out T state)
        {
            CheckIndex(index);
            state = _states[index];
            return _isSet[index];
        }

        public void Set(int index, in T state)
        {
            CheckIndex(index);
            _states[index] = state;
            _isSet[index] = true;
        }

        /// <summary>Unsets the state of the recorded object at <paramref name="index"/>.</summary>
        public void Reset(int index)
        {
            CheckIndex(index);
            _states[index] = default;
            _isSet[index] = false;
        }

        private void CheckIndex(int index)
        {
            if ((uint)index >= (uint)_count)
                throw new ArgumentOutOfRangeException(nameof(index));
        }

        void IRecordedObjectStates.Add()
        {
            if (_count == _states.Length)
            {
                Array.Resize(ref _states, _states.Length * 2);
                Array.Resize(ref _isSet, _isSet.Length * 2);
            }

            _states[_count] = default;
            _isSet[_count] = false;
            _count++;
        }

        void IRecordedObjectStates.RemoveSwapBack(int index)
        {
            var last = --_count;
            _states[index] = _states[last];
            _isSet[index] = _isSet[last];
            // Releases the references the state may hold (e.g. a GameObject).
            _states[last] = default;
            _isSet[last] = false;
        }

        void IRecordedObjectStates.Clear()
        {
            Array.Clear(_states, 0, _count);
            Array.Clear(_isSet, 0, _count);
            _count = 0;
        }
    }

    internal interface IRecordedObjectStates
    {
        void Add();

        void RemoveSwapBack(int index);

        void Clear();
    }
}
