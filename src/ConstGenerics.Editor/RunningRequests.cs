using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Microsoft.CodeAnalysis;

namespace ConstGenerics;

/// <summary>
/// Requests that were running when the compiler was extended have parsed files without const generics. When such a request
/// goes on, it starts again with a repaired solution.
/// </summary>
/// <remarks>
/// The requests are async methods with the solution as an argument. C# compiles those to classes with a method
/// <c>MoveNext</c>, which runs once at the start and once after each <c>await</c>, and with fields for the arguments and for
/// the place where to go on: -1 is the start.
/// </remarks>
internal static class RunningRequests
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const int Start = -1;

    /// <summary>Solutions of requests that started with the extended compiler, or that were repaired.</summary>
    private static readonly ConditionalWeakTable<Solution, object> Fresh = new();

    public static void Install(Harmony harmony, Type service)
    {
        var transpiler = new HarmonyMethod(typeof(RunningRequests).GetMethod(nameof(AddCall), BindingFlags.Static | BindingFlags.NonPublic));
        foreach (Type type in WithNested(service))
        {
            if (typeof(IAsyncStateMachine).IsAssignableFrom(type) && !type.ContainsGenericParameters && StateOf(type) is not null && SolutionOf(type) is not null)
            {
                harmony.Patch(type.GetMethod("MoveNext", Any), transpiler: transpiler);
            }
        }

        static IEnumerable<Type> WithNested(Type type) => type.GetNestedTypes(Any).SelectMany(WithNested).Prepend(type);
    }

    /// <summary>Called at the start of each <c>MoveNext</c>.</summary>
    public static void OnMoveNext(ref int state, ref Solution solution)
    {
        try
        {
            if (state < Start || solution is null || Fresh.TryGetValue(solution, out _))
            {
                return;
            }

            if (state != Start || !RequestGate.IsOpen)
            {
                RequestGate.Wait();
                solution = Reparsing.Change(solution, withPlaceholders: true);
                Log.Write("a running request started again");
                state = Start;
            }

            Fresh.GetValue(solution, static _ => "");
        }
        catch (Exception e)
        {
            Log.Write("a running request can't start again: " + e);
        }
    }

    private static FieldInfo? StateOf(Type type) => type.GetField("<>1__state", Any);

    private static FieldInfo? SolutionOf(Type type) => type.GetFields(Any).Where(f => f.FieldType == typeof(Solution)).ToArray() is [var only] ? only : null;

    private static IEnumerable<CodeInstruction> AddCall(IEnumerable<CodeInstruction> code, MethodBase original) =>
    [
        new(OpCodes.Ldarg_0),
        new(OpCodes.Ldflda, StateOf(original.DeclaringType)),
        new(OpCodes.Ldarg_0),
        new(OpCodes.Ldflda, SolutionOf(original.DeclaringType)),
        new(OpCodes.Call, typeof(RunningRequests).GetMethod(nameof(OnMoveNext))),
        .. code,
    ];
}
