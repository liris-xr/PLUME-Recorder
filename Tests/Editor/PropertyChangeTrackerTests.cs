using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using PLUME.Base.Module.Unity.Common;
using UnityEngine;

namespace Tests.Editor
{
    [TestFixture]
    public class PropertyChangeTrackerTests
    {
        private sealed class TaggedChanges : PropertyChanges
        {
            public bool Tagged;

            public override void Clear()
            {
                base.Clear();
                Tagged = false;
            }
        }

        private PropertyChangeTracker<string, PropertyChanges> _tracker;

        [SetUp]
        public void SetUp() => _tracker = new PropertyChangeTracker<string, PropertyChanges>();

        private static PropertyValue Float(float value) => new() { Value = new Vector4(value, 0, 0, 0) };

        [Test]
        public void MarkedProperties_AreTakenOnce()
        {
            _tracker.MarkChanged("a", 1);
            _tracker.MarkChanged("a", 2);
            _tracker.MarkAllChanged("b");

            var taken = _tracker.TakeChanges().ToDictionary(t => t.Object, t => t.Changes);
            Assert.That(taken["a"].AllProperties, Is.False);
            Assert.That(taken["a"].Properties, Is.EquivalentTo(new[] { 1, 2 }));
            Assert.That(taken["b"].AllProperties, Is.True);

            Assert.That(_tracker.HasChanges, Is.False);
            Assert.That(_tracker.TakeChanges(), Is.Empty);
            Assert.That(_tracker.TryTakeChanges("a", out _), Is.False);
        }

        [Test]
        public void ValueEqualToRecorded_IsNotTakenAgain()
        {
            var texture = new Texture2D(1, 1);
            try
            {
                Assert.That(_tracker.Take("a", 1, Float(1)), Is.True);
                Assert.That(_tracker.Take("a", 1, Float(1)), Is.False);
                // Vectors use Unity's approximate equality.
                Assert.That(_tracker.Take("a", 1, Float(1 + 1e-6f)), Is.False);
                Assert.That(_tracker.Take("a", 1, Float(2)), Is.True);
                Assert.That(_tracker.Take("a", 2, Float(2)), Is.True);
                Assert.That(_tracker.Take("b", 1, Float(2)), Is.True);

                Assert.That(_tracker.Take("a", 3, new PropertyValue { Int = 1 }), Is.True);
                Assert.That(_tracker.Take("a", 3, new PropertyValue { Int = 1 }), Is.False);
                Assert.That(_tracker.Take("a", 3, new PropertyValue { Int = 2 }), Is.True);

                Assert.That(_tracker.Take("a", 4, new PropertyValue { Object = texture }), Is.True);
                Assert.That(_tracker.Take("a", 4, new PropertyValue { Object = texture }), Is.False);
                Assert.That(_tracker.Take("a", 4, new PropertyValue()), Is.True);
            }
            finally
            {
                Object.DestroyImmediate(texture);
            }
        }

        [Test]
        public void FullState_TakesEveryPropertyAgain_ThenOnlyChanges()
        {
            _tracker.MarkChanged("a", 1);
            _tracker.TakeChanges();
            _tracker.Take("a", 1, Float(1));

            _tracker.RequestFullState();

            var taken = _tracker.TakeChanges();
            Assert.That(taken.Select(t => t.Object), Is.EqualTo(new[] { "a" }));
            Assert.That(taken[0].Changes.AllProperties, Is.True);
            Assert.That(_tracker.Take("a", 1, Float(1)), Is.True);

            Assert.That(_tracker.Take("a", 1, Float(1)), Is.False);
            Assert.That(_tracker.TakeChanges(), Is.Empty);
        }

        [Test]
        public void FullStateOfAnObject_TakesOnlyItsPropertiesAgain()
        {
            _tracker.Take("a", 1, Float(1));
            _tracker.Take("b", 1, Float(1));

            _tracker.RequestFullState("a");

            Assert.That(_tracker.TryTakeChanges("a", out var changes), Is.True);
            Assert.That(changes.AllProperties, Is.True);
            Assert.That(_tracker.TryTakeChanges("b", out _), Is.False);
            Assert.That(_tracker.Take("a", 1, Float(1)), Is.True);
            Assert.That(_tracker.Take("b", 1, Float(1)), Is.False);
        }

        // An object not taken yet is recorded with its changes anyway.
        [Test]
        public void FullState_IsRequestedForObjectsTakenBefore()
        {
            _tracker.MarkChanged("a", 1);
            _tracker.TakeChanges();
            _tracker.MarkChanged("b", 1);

            _tracker.RequestFullState();

            var taken = _tracker.TakeChanges().ToDictionary(t => t.Object, t => t.Changes.AllProperties);
            Assert.That(taken, Is.EqualTo(new Dictionary<string, bool> { { "a", true }, { "b", false } }));
        }

        [Test]
        public void ChangesMarkedWhileRecording_AreTakenNext()
        {
            _tracker.MarkChanged("a", 1);

            foreach (var (obj, changes) in _tracker.TakeChanges())
            {
                _tracker.MarkAllChanged(obj);
                Assert.That(changes.AllProperties, Is.False);
            }

            Assert.That(_tracker.HasChanges, Is.True);
            var taken = _tracker.TakeChanges();
            Assert.That(taken.Count, Is.EqualTo(1));
            Assert.That(taken[0].Changes.AllProperties, Is.True);
        }

        [Test]
        public void TakenChanges_AreReleasedByTheNextTake_AndReusedCleared()
        {
            var tracker = new PropertyChangeTracker<string, TaggedChanges>();
            tracker.MarkChanged("a", 1);
            tracker.GetChanges("a").Tagged = true;
            var first = tracker.TakeChanges()[0].Changes;
            tracker.TakeChanges();

            tracker.MarkChanged("b", 2);

            Assert.That(tracker.TryTakeChanges("b", out var second), Is.True);
            Assert.That(second, Is.SameAs(first));
            Assert.That(second.Properties, Is.EquivalentTo(new[] { 2 }));
            Assert.That(second.Tagged, Is.False);
        }

        [Test]
        public void RemovedObject_IsForgotten()
        {
            _tracker.MarkChanged("a", 1);
            _tracker.TakeChanges();
            _tracker.Take("a", 1, Float(1));
            _tracker.MarkChanged("a", 2);

            _tracker.Remove("a");

            Assert.That(_tracker.HasChanges, Is.False);
            _tracker.RequestFullState();
            Assert.That(_tracker.HasChanges, Is.False);
            Assert.That(_tracker.Take("a", 1, Float(1)), Is.True);
        }
    }
}
