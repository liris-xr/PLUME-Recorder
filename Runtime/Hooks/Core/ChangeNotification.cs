using System.Collections.Generic;
using System.Reflection;

namespace PLUME.Core.Hooks
{
    /// <summary>
    /// A type whose instances' changes made by other assemblies are notified: after each public property setter call,
    /// public field write and call to one of the <see cref="ChangingMethods"/> returning nothing (e.g.
    /// <c>Camera.CopyFrom</c>), and before each public field address-taking (in-place struct mutation) or call to one
    /// of the parameterless <see cref="ChangingMethods"/> returning a mutable settings object. A parameterless
    /// <see cref="NotifyMethod"/> watches the static properties of the type instead (e.g. <c>RenderSettings</c>).
    /// </summary>
    public readonly struct ChangeNotification
    {
        // By name: a type of a missing package, or renamed in another version, is never matched.
        public readonly string TypeFullName;

        // A public static method taking the changed instance as a UnityEngine.Object, or nothing for static members.
        public readonly MethodInfo NotifyMethod;

        public bool IsStatic => NotifyMethod.GetParameters().Length == 0;

        public readonly IReadOnlyCollection<string> ChangingMethods;

        public ChangeNotification(string typeFullName, MethodInfo notifyMethod,
            IReadOnlyCollection<string> changingMethods)
        {
            TypeFullName = typeFullName;
            NotifyMethod = notifyMethod;
            ChangingMethods = changingMethods;
        }
    }
}
