using System.Collections.Generic;
using System.Reflection;

namespace PLUME.Core.Hooks
{
    /// <summary>
    /// A type whose instances' changes made by other assemblies are notified: after each public property setter call
    /// and public field write, and before each public field address-taking (in-place struct mutation) or call to one of
    /// the <see cref="MutableGetters"/>, which return mutable settings objects.
    /// </summary>
    public readonly struct ChangeNotification
    {
        // By name: a type of a missing package, or renamed in another version, is never matched.
        public readonly string TypeFullName;

        // A public static method taking the changed instance as a UnityEngine.Object.
        public readonly MethodInfo NotifyMethod;

        public readonly IReadOnlyCollection<string> MutableGetters;

        public ChangeNotification(string typeFullName, MethodInfo notifyMethod, IReadOnlyCollection<string> mutableGetters)
        {
            TypeFullName = typeFullName;
            NotifyMethod = notifyMethod;
            MutableGetters = mutableGetters;
        }
    }
}
