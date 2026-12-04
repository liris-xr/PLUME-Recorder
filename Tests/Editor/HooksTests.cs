using System;
using System.Globalization;
using System.Reflection;
using NUnit.Framework;
using PLUME.Core.Hooks;
using UnityEngine;

namespace Tests.Editor
{
    [TestFixture]
    public class HooksTests
    {
        [Test]
        public void EnsureHookIsCompatibleSimplePasses()
        {
            var targetMethod = typeof(HooksTests).GetMethod(nameof(GenericMethod1));
            var hookMethod = typeof(HooksTests).GetMethod(nameof(GenericMethodHook));
            Assert.DoesNotThrow(() => HooksRegistry.CheckHookMethodValidity(hookMethod, targetMethod));
        }

        [Test]
        public void EnsureHookIsCompatibleWithTypeConstraintsThrowsIncompatibleConstraints()
        {
            var targetMethod = typeof(HooksTests).GetMethod(nameof(GenericMethod2));
            var hookMethod = typeof(HooksTests).GetMethod(nameof(GenericMethodHook));
            Assert.Throws<InvalidHookMethodException>(() =>
                HooksRegistry.CheckHookMethodValidity(hookMethod, targetMethod));
        }

        [Test]
        public void RegisterHook_WithMissingTarget_SkipsItAndReportsWhy()
        {
            var registry = new HooksRegistry();
            var hookMethod = typeof(HooksTests).GetMethod(nameof(GenericMethodHook));

            // A target removed or renamed in another Unity version is found as null.
            Assert.DoesNotThrow(() => registry.RegisterHook(hookMethod, null));

            Assert.IsEmpty(registry.Hooks);
            Assert.AreEqual(1, registry.Errors.Count);
        }

        // IL2CPP does not report the HasThis calling convention of instance methods.
        [Test]
        public void InstanceMethodHook_WithoutHasThisCallingConvention_IsValid()
        {
            var targetMethod = new WithoutHasThis(typeof(GameObject).GetMethod(nameof(GameObject.SetActive)));
            var hookMethod = typeof(HooksTests).GetMethod(nameof(SetActiveHook));
            Assert.DoesNotThrow(() => HooksRegistry.CheckHookMethodValidity(hookMethod, targetMethod));
        }

        [Test]
        public void HookedReflectionCall_OnDynamicMethod_IsInvoked()
        {
            Assert.AreEqual(42, Tests.HooksFixture.HooksFixture.InvokeDynamicMethod());
        }

        public static T GenericMethod1<T>(T value) where T : struct
        {
            return value;
        }

        public static T GenericMethod2<T>(T value) where T : class
        {
            return value;
        }

        public static void SetActiveHook(GameObject gameObject, bool value)
        {
        }

        private class WithoutHasThis : MethodInfo
        {
            private readonly MethodInfo _method;

            public WithoutHasThis(MethodInfo method) => _method = method;

            public override CallingConventions CallingConvention => CallingConventions.Standard;
            public override MethodAttributes Attributes => _method.Attributes;
            public override RuntimeMethodHandle MethodHandle => _method.MethodHandle;
            public override Type DeclaringType => _method.DeclaringType;
            public override Type ReflectedType => _method.ReflectedType;
            public override string Name => _method.Name;
            public override Type ReturnType => _method.ReturnType;
            public override ICustomAttributeProvider ReturnTypeCustomAttributes => _method.ReturnTypeCustomAttributes;
            public override ParameterInfo[] GetParameters() => _method.GetParameters();
            public override Type[] GetGenericArguments() => _method.GetGenericArguments();
            public override MethodInfo GetBaseDefinition() => _method.GetBaseDefinition();
            public override MethodImplAttributes GetMethodImplementationFlags() => _method.GetMethodImplementationFlags();
            public override object[] GetCustomAttributes(bool inherit) => _method.GetCustomAttributes(inherit);

            public override object[] GetCustomAttributes(Type attributeType, bool inherit) =>
                _method.GetCustomAttributes(attributeType, inherit);

            public override bool IsDefined(Type attributeType, bool inherit) => _method.IsDefined(attributeType, inherit);

            public override object Invoke(object obj, BindingFlags invokeAttr, Binder binder, object[] parameters,
                CultureInfo culture) => _method.Invoke(obj, invokeAttr, binder, parameters, culture);
        }

        public static T GenericMethodHook<T>(T value) where T : struct
        {
            Debug.Log("Hello from the hook method!");
            return GenericMethod1(value);
        }
    }
}