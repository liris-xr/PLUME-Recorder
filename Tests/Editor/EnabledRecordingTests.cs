using System;
using System.Collections.Generic;
using System.Linq;
using Google.Protobuf;
using Google.Protobuf.Reflection;
using NUnit.Framework;
using PLUME.Base.Module.Unity.Camera;
using UnityEngine;

namespace Tests.Editor
{
    /// <summary>
    /// Every component recorded with an enabled property has it recorded: by its module's samples, or by those of a
    /// module recording it as one of its base types (e.g. a UI image as a Graphic).
    /// </summary>
    [TestFixture]
    public class EnabledRecordingTests
    {
        private static readonly Dictionary<string, string> NotRecorded = new()
        {
            ["UnityEngine.MonoBehaviour"] = "scripts are only recorded for their UnityEvents",
            ["TMPro.TMP_Text"] = "abstract: its UI and 3D texts each record it",
        };

        [Test]
        public void EveryRecordedComponent_RecordsItsEnabledState()
        {
            var modules = typeof(CameraRecorderModule).Assembly.GetTypes()
                .Where(type => !type.IsAbstract && !type.ContainsGenericParameters)
                .Select(type => (Module: type, Recorded: RecordedComponent(type)))
                .Where(module => module.Recorded.Component != null)
                .ToList();

            var missing = modules
                .Where(module => module.Recorded.Component.GetProperty("enabled") != null &&
                                 !NotRecorded.ContainsKey(module.Recorded.Component.FullName!))
                .Where(module => !modules.Any(other => other.Recorded.RecordsEnabled &&
                                                       other.Recorded.Component.IsAssignableFrom(
                                                           module.Recorded.Component)))
                .Select(module => $"{module.Recorded.Component.Name} ({module.Module.Name})");

            Assert.That(missing, Is.Empty);
        }

        // The component type a module records, and whether its samples hold an enabled field: both read from the
        // generic arguments of its base types, the samples possibly in a frame data type, e.g. ComponentFrameData<…>.
        private static (Type Component, bool RecordsEnabled) RecordedComponent(Type module)
        {
            var arguments = new List<Type>();
            for (var type = module.BaseType; type != null; type = type.BaseType)
            {
                if (type.IsGenericType)
                    arguments.AddRange(type.GetGenericArguments().SelectMany(argument =>
                        argument.IsGenericType ? argument.GetGenericArguments().Prepend(argument) : new[] { argument }));
            }

            var component = arguments.FirstOrDefault(typeof(Component).IsAssignableFrom);
            var recordsEnabled = arguments.Where(typeof(IMessage).IsAssignableFrom)
                .Select(message => (MessageDescriptor)message.GetProperty("Descriptor")!.GetValue(null))
                .Any(HasEnabledField);
            return (component, recordsEnabled);
        }

        // Directly or in a nested message, e.g. the properties shared by every collider.
        private static bool HasEnabledField(MessageDescriptor descriptor) =>
            descriptor.Fields.InDeclarationOrder().Any(field => field.Name == "enabled" ||
                                                                field.FieldType == FieldType.Message &&
                                                                field.MessageType != descriptor &&
                                                                field.MessageType.Fields.InDeclarationOrder()
                                                                    .Any(nested => nested.Name == "enabled"));
    }
}
