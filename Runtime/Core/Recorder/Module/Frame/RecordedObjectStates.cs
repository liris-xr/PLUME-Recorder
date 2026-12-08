using System;

namespace PLUME.Core.Recorder.Module.Frame
{
    /// <summary>
    /// A module's state per recorded object, stored at the object's index in the recorded objects list so that frame
    /// loops access it without lookup. Kept in sync by
    /// <see cref="ObjectRecorderModule{TObjectIdentifier,TObjectSafeRef,TFrameData}"/>.
    /// </summary>
    public sealed class RecordedObjectStates<T> : IRecordedObjectStates
    {
        private T[] _states = new T[64];
        private bool[] _isSet = new bool[64];
        private int _count;

        public ref T this[int index]
        {
            get
            {
                CheckIndex(index);
                return ref _states[index];
            }
        }

        public bool TryGet(int index, out T state)
        {
            CheckIndex(index);
            state = _states[index];
            return _isSet[index];
        }

        public bool IsSet(int index)
        {
            CheckIndex(index);
            return _isSet[index];
        }

        /// <summary>The state at <paramref name="index"/>, marked as set.</summary>
        public ref T SetRef(int index)
        {
            CheckIndex(index);
            _isSet[index] = true;
            return ref _states[index];
        }

        public void Set(int index, in T state)
        {
            CheckIndex(index);
            _states[index] = state;
            _isSet[index] = true;
        }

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

    /// <summary>
    /// A store kept at the recorded objects' indices: <see cref="Add"/> is called once an object is appended to them,
    /// <see cref="RemoveSwapBack"/> once the last one is moved into the removed one's place.
    /// </summary>
    internal interface IRecordedObjectStates
    {
        void Add();

        void RemoveSwapBack(int index);

        void Clear();
    }
}
