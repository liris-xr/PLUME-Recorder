using System.Collections.Generic;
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

        public static bool Take<T>(bool full, ref T recorded, T current) =>
            Keep(full || !EqualityComparer<T>.Default.Equals(recorded, current), ref recorded, current);

        public static bool Take(bool full, ref float recorded, float current) =>
            Keep(full || Changed(recorded, current), ref recorded, current);

        public static bool Take(bool full, ref Vector2 recorded, Vector2 current) =>
            Keep(full || Changed(recorded, current), ref recorded, current);

        public static bool Take(bool full, ref Vector3 recorded, Vector3 current) =>
            Keep(full || Changed(recorded, current), ref recorded, current);

        public static bool Take(bool full, ref Vector4 recorded, Vector4 current) =>
            Keep(full || Changed(recorded, current), ref recorded, current);

        public static bool Take(bool full, ref Color recorded, Color current) =>
            Keep(full || Changed(recorded, current), ref recorded, current);

        public static bool Take(bool full, ref Rect recorded, Rect current) =>
            Keep(full || Changed(recorded, current), ref recorded, current);

        /// <summary>Reference comparison: curves edited in place are not detected.</summary>
        public static bool Take(bool full, ref AnimationCurve recorded, AnimationCurve current) =>
            Keep(full || !ReferenceEquals(recorded, current), ref recorded, current);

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

        public static bool Changed(Vector2 recorded, Vector2 current) =>
            Changed(recorded.x, current.x) || Changed(recorded.y, current.y);

        public static bool Changed(Vector3 recorded, Vector3 current) =>
            Changed(recorded.x, current.x) || Changed(recorded.y, current.y) || Changed(recorded.z, current.z);

        public static bool Changed(Vector4 recorded, Vector4 current) =>
            Changed(recorded.x, current.x) || Changed(recorded.y, current.y) || Changed(recorded.z, current.z) ||
            Changed(recorded.w, current.w);

        public static bool Changed(Color recorded, Color current) =>
            Changed(recorded.r, current.r) || Changed(recorded.g, current.g) || Changed(recorded.b, current.b) ||
            Changed(recorded.a, current.a);

        public static bool Changed(Rect recorded, Rect current) =>
            Changed(recorded.x, current.x) || Changed(recorded.y, current.y) ||
            Changed(recorded.width, current.width) || Changed(recorded.height, current.height);

        public static Vector4 ToVector4(RectOffset offset) =>
            offset == null ? Vector4.zero : new Vector4(offset.left, offset.bottom, offset.right, offset.top);

        private static bool Keep<T>(bool changed, ref T recorded, T current)
        {
            if (changed)
                recorded = current;
            return changed;
        }
    }
}
