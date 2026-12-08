using System.Collections.Generic;
using UnityEngine;

namespace PLUME.Base.Module.Unity.Common
{
    /// <summary>The properties of an object, by name id, changed since it was last recorded.</summary>
    internal class PropertyChanges
    {
        /// <summary>Every property, e.g. after a shader change or for a full state.</summary>
        public bool AllProperties;

        public readonly HashSet<int> Properties = new();

        public virtual void Clear()
        {
            AllProperties = false;
            Properties.Clear();
        }
    }

    /// <summary>A recorded property value: a vector (a float or a bool in x), an integer or an object.</summary>
    internal struct PropertyValue
    {
        public Vector4 Value;
        public long Int;
        public Object Object;
    }

    /// <summary>
    /// Tracks the named properties of recorded objects (e.g. material or visual effect properties) that hooks notify as
    /// changed: the module reads once per recorded frame only the properties changed since the last one, and records a
    /// value only if it differs from the last recorded one. A full state (keyframe, creation) records every property.
    /// </summary>
    /// <typeparam name="TChanges">The changes of an object, pooled: the module can add its own.</typeparam>
    internal sealed class PropertyChangeTracker<TObject, TChanges> where TChanges : PropertyChanges, new()
    {
        private readonly Dictionary<TObject, TChanges> _changes = new();
        private readonly List<(TObject Object, TChanges Changes)> _taken = new();
        private readonly Stack<TChanges> _freeChanges = new();

        // The objects taken so far, with their recorded values, null until the first.
        private readonly Dictionary<TObject, Dictionary<int, PropertyValue>> _recorded = new();

        public bool HasChanges => _changes.Count > 0;

        /// <summary>The changes of the object to record at the next take, created on first access.</summary>
        public TChanges GetChanges(TObject obj)
        {
            if (!_changes.TryGetValue(obj, out var changes))
            {
                changes = _freeChanges.Count > 0 ? _freeChanges.Pop() : new TChanges();
                _changes[obj] = changes;
            }

            return changes;
        }

        public void MarkChanged(TObject obj, int nameId) => GetChanges(obj).Properties.Add(nameId);

        public void MarkAllChanged(TObject obj) => GetChanges(obj).AllProperties = true;

        /// <summary>
        /// Every property of the object is recorded at the next take, even if equal to its recorded value.
        /// </summary>
        public void RequestFullState(TObject obj)
        {
            MarkAllChanged(obj);
            if (_recorded.TryGetValue(obj, out var values))
                values?.Clear();
        }

        /// <summary>Requests the full state of every object taken so far, e.g. at a keyframe.</summary>
        public void RequestFullState()
        {
            foreach (var (obj, values) in _recorded)
            {
                MarkAllChanged(obj);
                values?.Clear();
            }
        }

        /// <summary>
        /// Takes the changes of every object, to record now. They are released by the next take: changes marked
        /// meanwhile, e.g. while recording these, are taken by the next one.
        /// </summary>
        public List<(TObject Object, TChanges Changes)> TakeChanges()
        {
            ReleaseTaken();
            foreach (var (obj, changes) in _changes)
            {
                _taken.Add((obj, changes));
                _recorded.TryAdd(obj, null);
            }

            _changes.Clear();
            return _taken;
        }

        /// <summary>Takes the changes of one object, like <see cref="TakeChanges"/>.</summary>
        public bool TryTakeChanges(TObject obj, out TChanges changes)
        {
            ReleaseTaken();
            if (!_changes.Remove(obj, out changes))
                return false;

            _taken.Add((obj, changes));
            _recorded.TryAdd(obj, null);
            return true;
        }

        /// <summary>
        /// Whether the value differs from the recorded one, which it then replaces. Vectors are compared with Unity's
        /// approximate equality, integers exactly and objects by reference.
        /// </summary>
        public bool Take(TObject obj, int nameId, in PropertyValue value)
        {
            _recorded.TryGetValue(obj, out var values);
            if (values == null)
                _recorded[obj] = values = new Dictionary<int, PropertyValue>();
            else if (values.TryGetValue(nameId, out var recorded) && recorded.Value == value.Value &&
                     recorded.Int == value.Int && ReferenceEquals(recorded.Object, value.Object))
                return false;

            values[nameId] = value;
            return true;
        }

        /// <summary>Forgets an object destroyed or no longer recorded.</summary>
        public void Remove(TObject obj)
        {
            if (_changes.Remove(obj, out var changes))
                Release(changes);
            _recorded.Remove(obj);
        }

        public void Clear()
        {
            ReleaseTaken();
            foreach (var changes in _changes.Values)
                Release(changes);
            _changes.Clear();
            _recorded.Clear();
        }

        private void ReleaseTaken()
        {
            foreach (var (_, changes) in _taken)
                Release(changes);
            _taken.Clear();
        }

        private void Release(TChanges changes)
        {
            changes.Clear();
            _freeChanges.Push(changes);
        }
    }
}
