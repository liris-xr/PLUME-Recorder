using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;
using Mono.Cecil.Rocks;
using PLUME.Core.Hooks;

namespace PLUME.Editor.CodeGen
{
    /// <summary>
    /// Replaces calls to hooked methods by calls to their hooks in an assembly.
    /// </summary>
    internal static class HookInjection
    {
        /// <summary>
        /// Replaces every call, callvirt and newobj targeting a hooked method by a call to its hook, and every delegate
        /// created from a hooked method (a method group, e.g. <c>AddListener(go.SetActive)</c>) by a delegate to its
        /// hook.
        /// </summary>
        /// <returns>The number of replaced instructions.</returns>
        public static int InjectHooks(IReadOnlyList<Hook> hooks, AssemblyDefinition assembly)
        {
            var module = assembly.MainModule;
            var resolvedHooksByTargetName = new Dictionary<string, List<ResolvedHook>>();

            foreach (var hook in hooks)
            {
                ResolvedHook resolvedHook;
                try
                {
                    var targetMethodDefinition = module.ImportReference(hook.TargetMethod).Resolve();

                    // Not resolvable from this assembly's references: the assembly cannot call it anyway.
                    if (targetMethodDefinition == null)
                        continue;

                    resolvedHook = new ResolvedHook(module.ImportReference(hook.HookMethod), targetMethodDefinition);
                }
                catch (AssemblyResolutionException)
                {
                    continue;
                }

                if (!resolvedHooksByTargetName.TryGetValue(resolvedHook.TargetMethodDefinition.Name, out var resolvedHooks))
                {
                    resolvedHooks = new List<ResolvedHook>();
                    resolvedHooksByTargetName[resolvedHook.TargetMethodDefinition.Name] = resolvedHooks;
                }

                resolvedHooks.Add(resolvedHook);
            }

            return GetAllMethods(assembly).Sum(method => InjectHooksInMethod(resolvedHooksByTargetName, method));
        }

        private static int InjectHooksInMethod(Dictionary<string, List<ResolvedHook>> resolvedHooksByTargetName,
            MethodDefinition methodDefinition)
        {
            if (!methodDefinition.HasBody)
                return 0;

            var injectedCount = 0;
            var instructions = methodDefinition.Body.Instructions;

            for (var i = 0; i < instructions.Count; i++)
            {
                var instruction = instructions[i];
                var isFunctionPointer = instruction.OpCode == OpCodes.Ldftn || instruction.OpCode == OpCodes.Ldvirtftn;

                if (instruction.OpCode != OpCodes.Call &&
                    instruction.OpCode != OpCodes.Callvirt &&
                    instruction.OpCode != OpCodes.Newobj &&
                    !isFunctionPointer)
                    continue;

                if (instruction.Operand is not MethodReference instrMethodRef)
                    continue;

                if (!resolvedHooksByTargetName.TryGetValue(instrMethodRef.Name, out var resolvedHooks))
                    continue;

                foreach (var resolvedHook in resolvedHooks)
                {
                    var targetMethodDef = resolvedHook.TargetMethodDefinition;

                    // Quick heuristic to check if the instruction is a call to the target method
                    if (instrMethodRef.Parameters.Count != targetMethodDef.Parameters.Count ||
                        instrMethodRef.Name != targetMethodDef.Name ||
                        instrMethodRef.DeclaringType.Name != targetMethodDef.DeclaringType.Name)
                        continue;

                    // Strict check to make sure the instruction is a call to the target method
                    if (instrMethodRef.Resolve() != targetMethodDef)
                        continue;

                    // A constrained. callvirt (a call on a generic receiver) cannot become a call: left unhooked.
                    if (instruction.Previous?.OpCode == OpCodes.Constrained)
                        break;

                    // A delegate binds a static hook to the target's instance as an extension method delegate does,
                    // which a value type instance cannot be.
                    if (isFunctionPointer && targetMethodDef.HasThis && targetMethodDef.DeclaringType.IsValueType)
                        break;

                    if (instrMethodRef is GenericInstanceMethod genericInstanceMethod)
                    {
                        var genericHookMethodRef = new GenericInstanceMethod(resolvedHook.HookMethodReference);

                        foreach (var genericArgument in genericInstanceMethod.GenericArguments)
                            genericHookMethodRef.GenericArguments.Add(genericArgument);

                        foreach (var genericParameter in genericInstanceMethod.GenericParameters)
                            genericHookMethodRef.GenericParameters.Add(genericParameter);

                        instruction.Operand = genericHookMethodRef;
                    }
                    else
                    {
                        instruction.Operand = resolvedHook.HookMethodReference;
                    }

                    // Rewritten in place: branches and sequence points pointing at the instruction stay valid.
                    if (!isFunctionPointer)
                    {
                        instruction.OpCode = OpCodes.Call;
                    }
                    else if (instruction.OpCode == OpCodes.Ldvirtftn)
                    {
                        // ldvirtftn reads the function from the instance pushed again before it (dup): a static hook
                        // does not need that copy.
                        methodDefinition.Body.GetILProcessor().InsertBefore(instruction, Instruction.Create(OpCodes.Pop));
                        instruction.OpCode = OpCodes.Ldftn;
                        i++;
                    }

                    injectedCount++;
                    break;
                }
            }

            return injectedCount;
        }

        /// <summary>
        /// Notifies the changes the assembly makes to instances of watched types (see <see cref="ChangeNotification"/>).
        /// The assembly defining a watched type is not changed: its own writes are its internal bookkeeping.
        /// </summary>
        /// <returns>The number of notified instructions.</returns>
        public static int InjectChangeNotifications(IReadOnlyList<ChangeNotification> notifications,
            AssemblyDefinition assembly)
        {
            var notificationsByType = new Dictionary<string, ChangeNotification>();
            foreach (var notification in notifications)
                notificationsByType[notification.TypeFullName] = notification;

            return notificationsByType.Count == 0
                ? 0
                : GetAllMethods(assembly).Sum(method => InjectChangeNotificationsInMethod(notificationsByType, method));
        }

        private static int InjectChangeNotificationsInMethod(Dictionary<string, ChangeNotification> notificationsByType,
            MethodDefinition methodDefinition)
        {
            if (!methodDefinition.HasBody)
                return 0;

            var body = methodDefinition.Body;
            var module = methodDefinition.Module;
            var il = body.GetILProcessor();
            var temporaries = new Dictionary<(int, string), VariableDefinition>();
            var injectedCount = 0;

            VariableDefinition GetTemporary(int argumentIndex, TypeReference type)
            {
                if (!temporaries.TryGetValue((argumentIndex, type.FullName), out var temporary))
                {
                    temporary = new VariableDefinition(type);
                    body.Variables.Add(temporary);
                    temporaries[(argumentIndex, type.FullName)] = temporary;
                }

                return temporary;
            }

            for (var i = 0; i < body.Instructions.Count; i++)
            {
                var instruction = body.Instructions[i];

                if (!TryGetChange(instruction, notificationsByType, module, out var notification, out var arguments))
                    continue;

                // Long branches only: the inserted instructions could push short branch targets out of range.
                if (injectedCount++ == 0)
                    body.SimplifyMacros();

                var notify = il.Create(OpCodes.Call, module.ImportReference(notification.NotifyMethod));

                // Nothing to keep on the stack: notified after the change.
                if (notification.IsStatic)
                {
                    il.InsertAfter(instruction, notify);
                    i++;
                    continue;
                }

                var original = CopyInstruction(il, instruction);

                // The instruction itself becomes the first of the sequence, so that branches to it still run it all.
                var sequence = new List<Instruction>();
                if (arguments == null)
                {
                    // [instance] -> notify before the instruction (address taken, or mutable object returned).
                    sequence.Add(il.Create(OpCodes.Dup));
                    sequence.Add(notify);
                    sequence.Add(original);
                }
                else
                {
                    // [instance, arguments...] -> notify after the change, the instance being kept under the arguments.
                    for (var a = arguments.Count - 1; a >= 0; a--)
                        sequence.Add(il.Create(OpCodes.Stloc, GetTemporary(a, arguments[a])));
                    sequence.Add(il.Create(OpCodes.Dup));
                    for (var a = 0; a < arguments.Count; a++)
                        sequence.Add(il.Create(OpCodes.Ldloc, GetTemporary(a, arguments[a])));
                    sequence.Add(original);
                    sequence.Add(notify);
                }

                instruction.OpCode = sequence[0].OpCode;
                instruction.Operand = sequence[0].Operand;
                var previous = instruction;
                foreach (var next in sequence.Skip(1))
                {
                    il.InsertAfter(previous, next);
                    previous = next;
                }

                i += sequence.Count - 1;
            }

            if (injectedCount > 0)
                body.OptimizeMacros();

            return injectedCount;
        }

        /// <summary>
        /// Whether the instruction changes an instance of a watched type of another assembly: a public property setter
        /// call, field write or changing method call (<paramref name="arguments"/> are the types of the values it
        /// takes), or a public field address-taking or mutable getter call (<paramref name="arguments"/> is null).
        /// </summary>
        private static bool TryGetChange(Instruction instruction,
            Dictionary<string, ChangeNotification> notificationsByType, ModuleDefinition module,
            out ChangeNotification notification, out IReadOnlyList<TypeReference> arguments)
        {
            notification = default;
            arguments = null;

            if (instruction.Operand is MethodReference method &&
                (instruction.OpCode == OpCodes.Call || instruction.OpCode == OpCodes.Callvirt) &&
                instruction.Previous?.OpCode != OpCodes.Constrained &&
                notificationsByType.TryGetValue(method.DeclaringType.FullName, out notification) &&
                method.HasThis != notification.IsStatic)
            {
                var methodDefinition = method.Resolve();
                if (methodDefinition == null || !methodDefinition.IsPublic ||
                    methodDefinition.Module.Assembly.Name.Name == module.Assembly.Name.Name)
                    return false;

                if (methodDefinition.IsSetter && method.Parameters.Count == 1)
                {
                    arguments = new[] { method.Parameters[0].ParameterType };
                    return true;
                }

                // Generic arguments cannot type the temporaries.
                if (!notification.ChangingMethods.Contains(methodDefinition.Name) || method.IsGenericInstance ||
                    method.HasGenericParameters)
                    return false;

                // The object returned is changed after the call: only notifiable before, with the instance on top.
                if (method.ReturnType.MetadataType != MetadataType.Void)
                    return method.Parameters.Count == 0;

                arguments = method.Parameters.Select(parameter => parameter.ParameterType).ToList();
                return true;
            }

            if (instruction.Operand is FieldReference field &&
                (instruction.OpCode == OpCodes.Stfld || instruction.OpCode == OpCodes.Ldflda) &&
                notificationsByType.TryGetValue(field.DeclaringType.FullName, out notification))
            {
                var fieldDefinition = field.Resolve();
                if (fieldDefinition == null || !fieldDefinition.IsPublic || fieldDefinition.IsStatic ||
                    notification.IsStatic ||
                    fieldDefinition.Module.Assembly.Name.Name == module.Assembly.Name.Name)
                    return false;

                if (instruction.OpCode == OpCodes.Stfld)
                    arguments = new[] { field.FieldType };
                return true;
            }

            return false;
        }

        private static Instruction CopyInstruction(ILProcessor il, Instruction instruction) => instruction.Operand switch
        {
            MethodReference method => il.Create(instruction.OpCode, method),
            FieldReference field => il.Create(instruction.OpCode, field),
            _ => throw new System.ArgumentException($"Unexpected operand of {instruction}")
        };

        private static IEnumerable<MethodDefinition> GetAllMethods(AssemblyDefinition assembly)
        {
            return assembly.Modules.SelectMany(module => GetTypesRecursively(module.Types))
                .SelectMany(type => type.Methods).Distinct();
        }

        private static IEnumerable<TypeDefinition> GetTypesRecursively(IEnumerable<TypeDefinition> types)
        {
            foreach (var type in types)
            {
                yield return type;

                foreach (var nestedType in GetTypesRecursively(type.NestedTypes))
                    yield return nestedType;
            }
        }

        private readonly struct ResolvedHook
        {
            public readonly MethodReference HookMethodReference;
            public readonly MethodDefinition TargetMethodDefinition;

            public ResolvedHook(MethodReference hookMethodReference, MethodDefinition targetMethodDefinition)
            {
                HookMethodReference = hookMethodReference;
                TargetMethodDefinition = targetMethodDefinition;
            }
        }
    }

    /// <summary>
    /// The post-processor runs on .NET, where reflected core types live in System.Private.CoreLib: references to
    /// it must be redirected to the core library the compiled assembly actually references.
    /// </summary>
    internal sealed class CoreLibReflectionImporterProvider : IReflectionImporterProvider
    {
        public IReflectionImporter GetReflectionImporter(ModuleDefinition module) => new CoreLibReflectionImporter(module);

        private sealed class CoreLibReflectionImporter : DefaultReflectionImporter
        {
            private readonly AssemblyNameReference _coreLibrary;

            public CoreLibReflectionImporter(ModuleDefinition module) : base(module)
            {
                _coreLibrary = module.AssemblyReferences.FirstOrDefault(reference =>
                    reference.Name is "mscorlib" or "netstandard" or "System.Private.CoreLib");
            }

            public override AssemblyNameReference ImportReference(AssemblyName name)
            {
                return _coreLibrary != null && name.Name == "System.Private.CoreLib"
                    ? _coreLibrary
                    : base.ImportReference(name);
            }
        }
    }
}
