using Unity.Burst;
using Unity.Mathematics;

namespace PLUME
{
    public static class MathUtils
    {
        /// <summary>
        /// Returns the angle between two quaternions in radians.
        /// </summary>
        /// <param name="a"></param>
        /// <param name="b"></param>
        /// <returns>Returns the angle in radians.</returns>
        [BurstCompile]
        public static float Angle(quaternion a, quaternion b)
        {
            var z = math.abs(math.dot(a, b));
            return 2 * math.acos(z);
        }
    }
}