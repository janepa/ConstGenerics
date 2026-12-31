using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Symbols;

namespace ConstGenerics;

/// <summary>
/// Makes the nodes that stand for expressions in the compiler. In Roslyn 5.15, which VS Code has, their constructors have one more parameter
/// than in 5.12: whether the code is in an unsafe region.
/// </summary>
internal static class BoundNodes
{
    public static T Make<T>(SyntaxNode syntax, params object?[] arguments)
        where T : BoundExpression => Constructor<T>.Make([syntax, .. arguments]);

    public static BoundExpression Call(SyntaxNode syntax, BoundExpression? receiver, MethodSymbol method, ImmutableArray<BoundExpression> arguments, ImmutableArray<RefKind> kinds)
    {
        MethodInfo synthesized = typeof(BoundCall).GetMethods(Patches.All).Single(m => m.Name == "Synthesized" && m.GetParameters().Any(p => p.ParameterType == typeof(ImmutableArray<RefKind>)));
        object?[] own = [syntax, receiver, ThreeState.False, method, arguments, kinds];
        return (BoundExpression)synthesized.Invoke(null, synthesized.GetParameters().Length == own.Length ? own : [syntax, false, .. own.Skip(1)]);
    }

    /// <exception cref="MissingMethodException">The compiler has no constructor with these parameters.</exception>
    public static void Check()
    {
        _ = Constructor<BoundLiteral>.Exists && Constructor<BoundTypeExpression>.Exists && Constructor<BoundConversion>.Exists && Constructor<BoundConditionalOperator>.Exists
            && Constructor<BoundBinaryOperator>.Exists && Constructor<BoundPropertyAccess>.Exists ? true : throw new MissingMethodException(nameof(BoundExpression), ".ctor");
    }

    private static class Constructor<T>
        where T : BoundExpression
    {
        private static readonly List<(ConstructorInfo Constructor, ParameterInfo[] Parameters)> All =
            [.. typeof(T).GetConstructors(Patches.All).Where(c => !c.IsStatic).Select(c => (c, c.GetParameters()))];

        public static bool Exists => All.Count > 0;

        public static T Make(object?[] arguments)
        {
            foreach ((ConstructorInfo constructor, ParameterInfo[] parameters) in All)
            {
                if (Match(parameters, arguments) is { } values)
                {
                    return (T)constructor.Invoke(values);
                }
            }

            throw new MissingMethodException(typeof(T).Name, ".ctor");
        }

        private static object?[]? Match(ParameterInfo[] parameters, object?[] arguments)
        {
            object?[] values = new object?[parameters.Length];
            int next = 0;
            for (int i = 0; i < parameters.Length; i++)
            {
                if (parameters[i].Name is "isInUnsafeRegion" or "hasErrors")
                {
                    values[i] = false;
                }
                else if (next < arguments.Length && (arguments[next] is { } value ? parameters[i].ParameterType.IsInstanceOfType(value) : !parameters[i].ParameterType.IsValueType))
                {
                    values[i] = arguments[next++];
                }
                else
                {
                    return null;
                }
            }

            return next == arguments.Length ? values : null;
        }
    }
}
