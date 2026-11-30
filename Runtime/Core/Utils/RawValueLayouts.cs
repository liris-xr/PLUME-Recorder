using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using PLUME.Sample.Unity;
using Unity.Collections.LowLevel.Unsafe;

namespace PLUME.Core.Utils
{
    /// <summary>
    /// Memory layouts of the types of values recorded as raw bytes, measured from the running types, so that readers
    /// decode any of them without knowing it (e.g. a type of a plugin, or changed by a new Unity version).
    /// </summary>
    internal static class RawValueLayouts
    {
        private const BindingFlags InstanceFields =
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private static readonly Dictionary<Type, ScalarType> ScalarTypes = new()
        {
            { typeof(bool), ScalarType.Bool },
            { typeof(sbyte), ScalarType.Int8 },
            { typeof(byte), ScalarType.Uint8 },
            { typeof(short), ScalarType.Int16 },
            { typeof(ushort), ScalarType.Uint16 },
            { typeof(int), ScalarType.Int32 },
            { typeof(uint), ScalarType.Uint32 },
            { typeof(long), ScalarType.Int64 },
            { typeof(ulong), ScalarType.Uint64 },
            { typeof(float), ScalarType.Float32 },
            { typeof(double), ScalarType.Float64 },
            { typeof(char), ScalarType.Char16 }
        };

        // Measured once per type, as reflection is slow. Null for the types that cannot be described.
        private static readonly Dictionary<Type, RawValueLayout> Layouts = new();

        /// <returns>Null if the type holds references, whose bytes have no meaning outside the recording process.
        /// </returns>
        public static RawValueLayout Get(Type type)
        {
            if (Layouts.TryGetValue(type, out var layout))
                return layout;

            try
            {
                layout = new RawValueLayout { Type = type.FullName ?? type.Name };
                // Before measuring the size, which Unity only supports for value types.
                AddFields(layout, type, null, 0);
                layout.Size = (uint)UnsafeUtility.SizeOf(type);
            }
            catch (NotSupportedException e)
            {
                Logger.LogWarning($"Values of type {type} are recorded without their value: {e.Message}");
                layout = null;
            }

            Layouts[type] = layout;
            return layout;
        }

        private static void AddFields(RawValueLayout layout, Type type, string name, int offset)
        {
            if (TryGetScalarType(type, out var scalarType))
            {
                layout.Fields.Add(new RawValueField
                {
                    Name = name ?? "value", Offset = (uint)offset, Type = scalarType, Count = 1,
                    Enumeration = type.IsEnum ? DescribeEnum(type) : null
                });
                return;
            }

            if (!type.IsValueType)
                throw new NotSupportedException($"{type} is a reference type, whose bytes cannot be recorded.");

            foreach (var field in type.GetFields(InstanceFields))
            {
                var fieldName = name == null ? field.Name : name + '.' + field.Name;
                var fieldOffset = offset + UnsafeUtility.GetFieldOffset(field);

                if (field.GetCustomAttribute<FixedBufferAttribute>() is { } buffer &&
                    TryGetScalarType(buffer.ElementType, out var elementType))
                {
                    layout.Fields.Add(new RawValueField
                    {
                        Name = fieldName, Offset = (uint)fieldOffset, Type = elementType, Count = (uint)buffer.Length
                    });
                    continue;
                }

                AddFields(layout, field.FieldType, fieldName, fieldOffset);
            }
        }

        private static EnumDescription DescribeEnum(Type type)
        {
            var description = new EnumDescription { Flags = type.IsDefined(typeof(FlagsAttribute), false) };

            foreach (var member in type.GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                var value = member.GetRawConstantValue();
                description.Members.Add(new EnumMember
                {
                    Name = member.Name, Value = value is ulong bits ? unchecked((long)bits) : Convert.ToInt64(value)
                });
            }

            return description;
        }

        private static bool TryGetScalarType(Type type, out ScalarType scalarType) =>
            ScalarTypes.TryGetValue(type.IsEnum ? Enum.GetUnderlyingType(type) : type, out scalarType);
    }
}
