using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace PLUME.Base.Module.Unity.Common
{
    /// <summary>
    /// Change tests used by the polled modules, against the last recorded value. <c>Take</c> returns whether a value
    /// is recorded (always on a full record) and then keeps it as the recorded value, so that slow changes accumulate
    /// until recorded. Floats use a tolerance relative to their magnitude, so layout round-off does not produce a
    /// sample every frame, and a change to or from NaN is a change.
    /// </summary>
    public static class StateDiff
    {
        public const float Epsilon = 1e-4f;

        /// <summary>References are compared by identity, so a different asset or component instance is a change
        /// (Unity objects' own equality would query the engine), except strings, compared by value.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool Take<T>(bool full, ref T recorded, T current) =>
            Keep(full || !(default(T) == null
                ? ReferenceEquals(recorded, current) || (recorded is string text && text.Equals(current))
                : EqualityComparer<T>.Default.Equals(recorded, current)), ref recorded, current);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool Take(bool full, ref float recorded, float current) =>
            Keep(full || Changed(recorded, current), ref recorded, current);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool Take(bool full, ref Vector2 recorded, Vector2 current) =>
            Keep(full || Changed(recorded, current), ref recorded, current);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool Take(bool full, ref Vector3 recorded, Vector3 current) =>
            Keep(full || Changed(recorded, current), ref recorded, current);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool Take(bool full, ref Vector4 recorded, Vector4 current) =>
            Keep(full || Changed(recorded, current), ref recorded, current);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool Take(bool full, ref Color recorded, Color current) =>
            Keep(full || Changed(recorded, current), ref recorded, current);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool Take(bool full, ref Rect recorded, Rect current) =>
            Keep(full || Changed(recorded, current), ref recorded, current);

        /// <summary>Reference comparison: curves edited in place are not detected.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool Take(bool full, ref AnimationCurve recorded, AnimationCurve current) =>
            Keep(full || !ReferenceEquals(recorded, current), ref recorded, current);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool Changed(float recorded, float current)
        {
            if (recorded == current)
                return false;
            if (float.IsNaN(recorded) || float.IsNaN(current))
                return !(float.IsNaN(recorded) && float.IsNaN(current));
            if (float.IsInfinity(recorded) || float.IsInfinity(current))
                return true;
            return Mathf.Abs(recorded - current) >
                   Epsilon * Mathf.Max(1f, Mathf.Max(Mathf.Abs(recorded), Mathf.Abs(current)));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool Changed(Vector2 recorded, Vector2 current) =>
            Changed(recorded.x, current.x) || Changed(recorded.y, current.y);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool Changed(Vector3 recorded, Vector3 current) =>
            Changed(recorded.x, current.x) || Changed(recorded.y, current.y) || Changed(recorded.z, current.z);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool Changed(Vector4 recorded, Vector4 current) =>
            Changed(recorded.x, current.x) || Changed(recorded.y, current.y) || Changed(recorded.z, current.z) ||
            Changed(recorded.w, current.w);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool Changed(Color recorded, Color current) =>
            Changed(recorded.r, current.r) || Changed(recorded.g, current.g) || Changed(recorded.b, current.b) ||
            Changed(recorded.a, current.a);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool Changed(Rect recorded, Rect current) =>
            Changed(recorded.x, current.x) || Changed(recorded.y, current.y) ||
            Changed(recorded.width, current.width) || Changed(recorded.height, current.height);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static bool Changed(Matrix4x4 recorded, Matrix4x4 current) =>
            Changed(recorded.GetColumn(0), current.GetColumn(0)) || Changed(recorded.GetColumn(1), current.GetColumn(1)) ||
            Changed(recorded.GetColumn(2), current.GetColumn(2)) || Changed(recorded.GetColumn(3), current.GetColumn(3));

        public static Vector4 ToVector4(RectOffset offset) =>
            offset == null ? Vector4.zero : new Vector4(offset.left, offset.bottom, offset.right, offset.top);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private static bool Keep<T>(bool changed, ref T recorded, T current)
        {
            if (changed)
                recorded = current;
            return changed;
        }
    }
}
