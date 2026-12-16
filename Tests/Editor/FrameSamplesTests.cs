using System.Linq;
using Google.Protobuf.WellKnownTypes;
using NUnit.Framework;
using PLUME.Base.Module.Unity.Common;
using PLUME.Core.Recorder.Module.Frame;
using Unity.Collections;

namespace Tests.Editor
{
    /// <summary>
    /// A frame never updates an object after its destruction, whatever the order in which the module records them.
    /// </summary>
    [TestFixture]
    public class FrameSamplesTests
    {
        // Creations, destructions and updates are told apart by their sample type.
        private readonly FrameSamples<int, Int32Value, BoolValue, StringValue, Empty> _samples =
            new(_ => new StringValue());

        [Test]
        public void UpdateAfterTheDestruction_IsDropped()
        {
            _samples.Destroy(1, new BoolValue());
            _samples.Update(1).Value = "changed";

            Assert.That(SampleTypes(), Is.EqualTo(new[] { nameof(BoolValue) }));
        }

        [Test]
        public void CreatedDestroyedThenUpdated_LeavesNoSample()
        {
            _samples.Create(1, new Int32Value());
            _samples.Destroy(1, new BoolValue());
            _samples.Update(1).Value = "changed";

            Assert.That(SampleTypes(), Is.Empty);
        }

        [Test]
        public void UpdateAfterARecreation_IsKept()
        {
            _samples.Destroy(1, new BoolValue());
            _samples.Create(1, new Int32Value());
            _samples.Update(1).Value = "changed";

            Assert.That(SampleTypes(),
                Is.EqualTo(new[] { nameof(BoolValue), nameof(Int32Value), nameof(StringValue) }));
        }

        // As a module recording the full state of an object created again, before its creation.
        [Test]
        public void UpdateBeforeARecreation_IsKept()
        {
            _samples.Destroy(1, new BoolValue());
            _samples.Update(1).Value = "full";
            _samples.Create(1, new Int32Value());

            Assert.That(SampleTypes(),
                Is.EqualTo(new[] { nameof(BoolValue), nameof(Int32Value), nameof(StringValue) }));
        }

        private string[] SampleTypes()
        {
            var frameData = ComponentFrameData<Int32Value, BoolValue, StringValue, Empty>.Pool.Get();
            using var writer = new FrameDataWriter(Allocator.Persistent);
            using var output = new NativeList<byte>(Allocator.Persistent);
            _samples.CopyTo(frameData);
            frameData.Serialize(writer);
            frameData.Dispose();
            writer.CopyTo(output);

            return PLUME.Sample.Unity.Frame.Parser.ParseFrom(output.AsArray().ToArray()).Data
                .Select(sample => sample.TypeUrl[(sample.TypeUrl.LastIndexOf('.') + 1)..]).ToArray();
        }
    }
}
