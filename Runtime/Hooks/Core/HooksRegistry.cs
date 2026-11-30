using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace PLUME.Core.Hooks
{
    public class HooksRegistry
    {
        public IReadOnlyList<Hook> Hooks => _hooks;

        public IReadOnlyList<ChangeNotification> ChangeNotifications => _changeNotifications;

        /// <summary>
        /// Why hooks were skipped: a target missing or changed in this Unity or package version, a callback that
        /// failed. The other hooks are still registered.
        /// </summary>
        public IReadOnlyList<string> Errors => _errors;

        private readonly List<Hook> _hooks = new();
        private readonly List<ChangeNotification> _changeNotifications = new();
        private readonly List<string> _errors = new();

        internal void RegisterHooksInternal()
        {
            var registerHooksCallbackAssembly = typeof(IRegisterHooksCallback).Assembly;
            RegisterHooksFrom(AppDomain.CurrentDomain.GetAssemblies()
                .Where(a => a == registerHooksCallbackAssembly || a.GetReferencedAssemblies()
                    .Any(ra => ra.FullName == registerHooksCallbackAssembly.GetName().FullName)));
        }

        /// <summary>
        /// Runs every <see cref="IRegisterHooksCallback"/> of the assemblies. Types that cannot be loaded and
        /// callbacks that fail are skipped and reported in <see cref="Errors"/>.
        /// </summary>
        internal void RegisterHooksFrom(IEnumerable<Assembly> assemblies)
        {
            foreach (var assembly in assemblies)
            {
                Type[] types;
                try
                {
                    types = assembly.GetTypes();
                }
                catch (ReflectionTypeLoadException e)
                {
                    types = e.Types.Where(type => type != null).ToArray();
                }

                foreach (var type in types)
                {
                    if (type.IsAbstract || !typeof(IRegisterHooksCallback).IsAssignableFrom(type))
                        continue;

                    try
                    {
                        ((IRegisterHooksCallback)Activator.CreateInstance(type)).RegisterHooks(this);
                    }
                    catch (Exception e)
                    {
                        _errors.Add($"Hooks of {type.FullName} were not all registered: {e.Message}");
                    }
                }
            }
        }

        /// <summary>
        /// Registers a hook, or skips it with an error if its target is missing (e.g. an API removed or renamed in
        /// this Unity version) or incompatible.
        /// </summary>
        public void RegisterHook(MethodInfo hookMethod, MethodBase targetMethod)
        {
            try
            {
                CheckHookMethodValidity(hookMethod, targetMethod);
            }
            catch (Exception e)
            {
                _errors.Add($"Skipped hook {hookMethod?.DeclaringType?.Name}.{hookMethod?.Name}: {e.Message}");
                return;
            }

            _hooks.Add(new Hook(hookMethod, targetMethod));
        }

        /// <summary>
        /// Notifies the changes of the instances of a type (see <see cref="ChangeNotification"/>) to
        /// <paramref name="notifyMethod"/>, so that state no hook targets is recorded without polling it.
        /// </summary>
        public void RegisterChangeNotifications(string typeFullName, MethodInfo notifyMethod,
            params string[] changingMethods)
        {
            var parameters = notifyMethod?.GetParameters();
            if (notifyMethod == null || !notifyMethod.IsStatic || parameters.Length > 1 ||
                parameters.Length == 1 && parameters[0].ParameterType != typeof(UnityEngine.Object))
            {
                _errors.Add($"Skipped the change notifications of {typeFullName}: invalid notify method.");
                return;
            }

            _changeNotifications.Add(new ChangeNotification(typeFullName, notifyMethod, changingMethods));
        }

        /// <summary>
        /// Registers each public static <paramref name="hookName"/> overload as the hook of the
        /// <paramref name="targetName"/> overload with the same signature, skipped with an error if there is none.
        /// </summary>
        public void RegisterOverloadHooks(Type hooksType, string hookName, Type targetType, string targetName)
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.Static;
            var targets = targetType.GetMethods(flags).Where(m => m.Name == targetName).ToArray();

            foreach (var hook in hooksType.GetMethods(flags).Where(m => m.Name == hookName))
                RegisterHook(hook, targets.FirstOrDefault(target => HaveSameSignature(hook, target)));
        }

        private static bool HaveSameSignature(MethodInfo hook, MethodInfo target)
        {
            var hookParams = hook.GetParameters();
            var targetParams = target.GetParameters();

            return hook.GetGenericArguments().Length == target.GetGenericArguments().Length &&
                   hookParams.Length == targetParams.Length &&
                   IsSameType(hook.ReturnType, target.ReturnType) &&
                   hookParams.Zip(targetParams, (h, t) => IsSameType(h.ParameterType, t.ParameterType)).All(same => same);
        }

        /// <summary>
        /// Whether two types are the same, a generic parameter of the hook matching the target's one at the same
        /// position, including inside a constructed type (e.g. AsyncInstantiateOperation&lt;T&gt;).
        /// </summary>
        private static bool IsSameType(Type hookType, Type targetType)
        {
            if (hookType.IsGenericParameter || targetType.IsGenericParameter)
                return hookType.IsGenericParameter && targetType.IsGenericParameter &&
                       hookType.GenericParameterPosition == targetType.GenericParameterPosition;

            if (hookType.ContainsGenericParameters || targetType.ContainsGenericParameters)
                return hookType.IsGenericType && targetType.IsGenericType &&
                       hookType.GetGenericTypeDefinition() == targetType.GetGenericTypeDefinition() &&
                       hookType.GetGenericArguments().Zip(targetType.GetGenericArguments(), IsSameType)
                           .All(same => same);

            return hookType == targetType;
        }

        internal static void CheckHookMethodValidity(MethodInfo hookMethod, MethodBase targetMethod)
        {
            if(hookMethod == null)
                throw new ArgumentNullException(nameof(hookMethod));
            
            if(targetMethod == null)
                throw new ArgumentNullException(nameof(targetMethod));
            
            CheckGenericArgumentsValidity(hookMethod, targetMethod);
            CheckParametersValidity(hookMethod, targetMethod);
            CheckReturnTypeValidity(hookMethod, targetMethod);
        }

        private static void CheckReturnTypeValidity(MethodInfo hookMethod, MethodBase targetMethod)
        {
            var targetReturnType = targetMethod switch
            {
                MethodInfo targetMethodInfo => targetMethodInfo.ReturnType,
                ConstructorInfo targetConstructorInfo => targetConstructorInfo.DeclaringType!,
                _ => throw new NotImplementedException()
            };

            // If targetMethod.ReturnType is a generic type, check that it is the same generic type as hookMethod.ReturnType
            if (hookMethod.ReturnType.IsGenericParameter != targetReturnType.IsGenericParameter)
                throw new InvalidHookMethodException(hookMethod, targetMethod,
                    "Expected return type {targetMethod.ReturnType}, got {hookMethod.ReturnType}.");

            if (targetReturnType.IsGenericParameter)
            {
                var targetGenericParamConstraints = targetReturnType.GetGenericParameterConstraints();
                var hookGenericParamConstraints = hookMethod.ReturnType.GetGenericParameterConstraints();

                if (!hookGenericParamConstraints.SequenceEqual(targetGenericParamConstraints))
                    throw new InvalidHookMethodException(hookMethod, targetMethod,
                        $"Expected return type {targetReturnType}, got {hookMethod.ReturnType}.");
            }
            else if (!IsSameType(hookMethod.ReturnType, targetReturnType) &&
                     !hookMethod.ReturnType.IsAssignableFrom(targetReturnType))
            {
                throw new InvalidHookMethodException(hookMethod, targetMethod,
                    $"Expected return type {targetReturnType}, got {hookMethod.ReturnType}.");
            }
        }

        private static void CheckParametersValidity(MethodInfo hookMethod, MethodBase targetMethod)
        {
            var hookParams = hookMethod.GetParameters();
            var targetParamsTypes = targetMethod.GetParameters().Select(p => p.ParameterType).ToList();

            var hasThis = targetMethod.CallingConvention.HasFlag(CallingConventions.HasThis);
            
            if (hasThis && targetMethod is not ConstructorInfo)
            {
                targetParamsTypes.Insert(0, targetMethod.DeclaringType);
            }
            
            if (hookParams.Length != targetParamsTypes.Count)
                throw new InvalidHookMethodException(hookMethod, targetMethod,
                    $"Expected {targetParamsTypes.Count} parameters, got {hookParams.Length}.");

            for (var i = 0; i < hookParams.Length; i++)
            {
                if (hookParams[i].ParameterType.IsGenericParameter != targetParamsTypes[i].IsGenericParameter)
                {
                    throw new InvalidHookMethodException(hookMethod, targetMethod,
                        $"Expected parameter {targetParamsTypes[i]}, got {hookParams[i].ParameterType}");
                }

                if (targetParamsTypes[i].IsGenericParameter)
                {
                    var targetGenericParamConstraints = targetParamsTypes[i].GetGenericParameterConstraints();
                    var hookGenericParamConstraints = hookParams[i].ParameterType.GetGenericParameterConstraints();

                    if (!hookGenericParamConstraints.SequenceEqual(targetGenericParamConstraints))
                        throw new InvalidHookMethodException(hookMethod, targetMethod,
                            $"Expected parameter {targetParamsTypes[i]}, got {hookParams[i].ParameterType}");
                }
                else if (!IsSameType(hookParams[i].ParameterType, targetParamsTypes[i]) &&
                         !hookParams[i].ParameterType.IsAssignableFrom(targetParamsTypes[i]))
                {
                    throw new InvalidHookMethodException(hookMethod, targetMethod,
                        $"Expected parameter {targetParamsTypes[i]}, got {hookParams[i].ParameterType}");
                }
            }
        }

        private static void CheckGenericArgumentsValidity(MethodInfo hookMethod, MethodBase targetMethod)
        {
            var hookGenericArgs = hookMethod.GetGenericArguments();
            var targetGenericArgs =
                targetMethod is ConstructorInfo ? Type.EmptyTypes : targetMethod.GetGenericArguments();

            if (hookGenericArgs.Length != targetGenericArgs.Length)
                throw new InvalidHookMethodException(hookMethod, targetMethod,
                    $"Expected {targetGenericArgs.Length} generic parameters, got {hookGenericArgs.Length}.");

            for (var i = 0; i < hookGenericArgs.Length; i++)
            {
                var hookGenericParamConstraints = hookGenericArgs[i].GetGenericParameterConstraints();
                var targetGenericParamConstraints = targetGenericArgs[i].GetGenericParameterConstraints();

                if (!hookGenericParamConstraints.SequenceEqual(targetGenericParamConstraints))
                    throw new InvalidHookMethodException(hookMethod, targetMethod,
                        $"Expected generic parameter {targetGenericArgs[i]}, got {hookGenericArgs[i]}");
            }
        }
    }
}