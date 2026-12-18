// PublicForwardsToInternalTests.cs — in the shipping assemblies a public member never calls a public sibling: overloads
// and twins (A1, A2) both forward to one internal implementation (AInternal). A public member that calls another public
// member makes the second one's contract (argument checks, guards, documented exceptions, trimming warnings, a subclass's
// override) part of the first one's by accident, and a change to one silently changes both.

#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using tik4net.Objects;

namespace tik4net.unittests.Objects
{
    [TestClass]
    public class PublicForwardsToInternalTests
    {
        [TestMethod]
        public void NoPublicMemberCallsAPublicSibling()
        {
            var problems = new List<string>();
            foreach (var type in ShippingTypes())
            {
                foreach (var caller in PublicMembers(type).Where(m => !IsExemptCaller(m)))
                {
                    foreach (var body in Bodies(caller))
                    {
                        foreach (var callee in Calls(body))
                        {
                            if (IsPublicSibling(callee, type) && !SameMember(callee, caller))
                                problems.Add(type.Name + "." + Describe(caller) + " → " + Describe(callee));
                        }
                    }
                }

                // A lambda's body is a method of a compiler-generated nested class; a call to a public sibling from there is
                // the same forwarding.
                foreach (var nested in type.GetNestedTypes(BindingFlags.NonPublic).Where(n => n.GetCustomAttribute<CompilerGeneratedAttribute>() != null
                             && n.GetCustomAttribute<StateMachineAttribute>() == null && !typeof(IAsyncStateMachine).IsAssignableFrom(n)))
                {
                    foreach (var body in nested.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    {
                        foreach (var callee in Calls(body))
                        {
                            if (IsPublicSibling(callee, type))
                                problems.Add(type.Name + ".(lambda " + body.Name + ") → " + Describe(callee));
                        }
                    }
                }
            }

            Assert.AreEqual(0, problems.Count, problems.Count + " public member(s) call a public sibling; forward both to an …Internal method:"
                + Environment.NewLine + string.Join(Environment.NewLine, problems.Distinct().OrderBy(p => p, StringComparer.Ordinal)));
        }

        /// <summary>Every public type of the four shipping assemblies, nested ones included.</summary>
        private static IEnumerable<Type> ShippingTypes()
            => new[]
                {
                    typeof(ITikConnection).Assembly, typeof(TikEntityAttribute).Assembly,
                    typeof(tik4net.Testing.TikFakeConnection).Assembly, typeof(tik4net.Ssh.Tik4NetSsh).Assembly,
                }
                .SelectMany(a => a.GetTypes())
                .Where(t => t.IsVisible);

        private static IEnumerable<MethodBase> PublicMembers(Type type)
            => type.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly);

        /// <summary>
        /// A public method of <paramref name="type"/> itself (of its generic definition, for a generic type), other than an
        /// exempt one.
        /// </summary>
        private static bool IsPublicSibling(MethodBase callee, Type type)
            => callee.IsPublic && !callee.IsConstructor && Definition(callee.DeclaringType) == Definition(type)
               && !IsOperator(callee) && !IsPropertyRead(callee);

        private static Type? Definition(Type? type) => type != null && type.IsGenericType ? type.GetGenericTypeDefinition() : type;

        /// <summary>
        /// What the rule does not cover, because there the .NET idiom is the point:
        /// <list type="bullet">
        /// <item>An operator or a conversion (<c>==</c>, <c>&lt;</c>, <c>implicit</c>), on either side. It is the language's
        /// spelling of a named member, and the design guidelines want it to mean exactly that member (<c>==</c> is
        /// <c>Equals</c>, an <c>implicit</c> from <c>string</c> is <c>Parse</c>); calling the member is what makes it so.</item>
        /// <item><c>Equals(object)</c> → <c>Equals(T)</c> and the other <see cref="object"/> overrides: the framework's contract
        /// is that the two answer alike.</item>
        /// <item>An <c>[Obsolete]</c> member: a redirect to its replacement, kept only so an old caller is told the new name.</item>
        /// </list>
        /// </summary>
        private static bool IsExemptCaller(MethodBase caller)
            => IsOperator(caller)
               || caller.Name is nameof(Equals) or nameof(GetHashCode) or nameof(ToString) or "CompareTo"
               || caller.GetCustomAttribute<ObsoleteAttribute>() != null
               || PropertyOf(caller)?.GetCustomAttribute<ObsoleteAttribute>() != null;

        /// <summary>The property <paramref name="accessor"/> is the getter or setter of, or <c>null</c>.</summary>
        private static PropertyInfo? PropertyOf(MethodBase accessor)
            => accessor.IsSpecialName && accessor.DeclaringType != null
                ? accessor.DeclaringType.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                    .FirstOrDefault(p => p.GetMethod == accessor || p.SetMethod == accessor)
                : null;

        private static bool IsOperator(MethodBase method) => method.IsSpecialName && method.Name.StartsWith("op_", StringComparison.Ordinal);

        /// <summary>A property getter: reading the object's state, not borrowing a sibling's behaviour.</summary>
        private static bool IsPropertyRead(MethodBase method) => method.IsSpecialName && method.Name.StartsWith("get_", StringComparison.Ordinal);

        private static bool SameMember(MethodBase a, MethodBase b)
            => (a is MethodInfo ma && ma.IsGenericMethod ? ma.GetGenericMethodDefinition() : a).MetadataToken == b.MetadataToken;

        private static string Describe(MethodBase method)
            => method.Name + "(" + string.Join(", ", method.GetParameters().Select(p => p.ParameterType.Name)) + ")";

        /// <summary>
        /// The IL that runs for <paramref name="method"/>: its own body, and for an async or iterator method the state
        /// machine's <c>MoveNext</c>, where the compiler moved the body.
        /// </summary>
        private static IEnumerable<MethodBase> Bodies(MethodBase method)
        {
            yield return method;
            var stateMachine = method.GetCustomAttribute<StateMachineAttribute>();
            if (stateMachine != null)
            {
                var moveNext = stateMachine.StateMachineType.GetMethod("MoveNext", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (moveNext != null)
                    yield return moveNext;
            }
        }

        private static readonly Dictionary<short, OpCode> OpCodesByValue = typeof(OpCodes)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Select(f => (OpCode)f.GetValue(null)!)
            .ToDictionary(o => o.Value);

        /// <summary>The methods <paramref name="method"/>'s IL calls (call, callvirt, ldftn, newobj excluded).</summary>
        private static IEnumerable<MethodBase> Calls(MethodBase method)
        {
            var il = method.GetMethodBody()?.GetILAsByteArray();
            if (il == null)
                yield break;

            var module = method.Module;
            Type[]? typeArgs = method.DeclaringType != null && method.DeclaringType.IsGenericType ? method.DeclaringType.GetGenericArguments() : null;
            Type[]? methodArgs = method.IsGenericMethod ? method.GetGenericArguments() : null;

            int pos = 0;
            while (pos < il.Length)
            {
                short value = il[pos] == 0xFE ? (short)(0xFE00 | il[pos + 1]) : il[pos];
                pos += il[pos] == 0xFE ? 2 : 1;
                var op = OpCodesByValue[value];

                int size = OperandSize(op, il, pos);
                if (op == OpCodes.Call || op == OpCodes.Callvirt || op == OpCodes.Ldftn)
                {
                    MethodBase? target = null;
                    try { target = module.ResolveMethod(BitConverter.ToInt32(il, pos), typeArgs, methodArgs); }
                    catch (ArgumentException) { }
                    if (target != null)
                        yield return target;
                }
                pos += size;
            }
        }

        private static int OperandSize(OpCode op, byte[] il, int pos)
        {
            switch (op.OperandType)
            {
                case OperandType.InlineNone: return 0;
                case OperandType.ShortInlineBrTarget:
                case OperandType.ShortInlineI:
                case OperandType.ShortInlineVar: return 1;
                case OperandType.InlineVar: return 2;
                case OperandType.InlineI8:
                case OperandType.InlineR: return 8;
                case OperandType.InlineSwitch: return 4 + 4 * BitConverter.ToInt32(il, pos);
                default: return 4;
            }
        }
    }
}
