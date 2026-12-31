using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Symbols;
using Microsoft.CodeAnalysis.CSharp.Symbols.Metadata.PE;
using Binder = Microsoft.CodeAnalysis.CSharp.Binder;
using LanguageParser = Microsoft.CodeAnalysis.CSharp.Syntax.InternalSyntax.LanguageParser;

namespace ConstGenerics;

/// <summary>
/// In an editor, the compiler has been running for a while. The JIT compiler may have copied small methods into the methods
/// that call them, and a patch doesn't reach those copies. An empty patch on such a caller has it compiled again, and a
/// method that is patched is never copied.
/// </summary>
internal sealed class InlinedCopies(Harmony harmony)
{
    /// <summary>The JIT compiler doesn't copy methods with more bytes of IL than this.</summary>
    private const int MaxSize = 130;

    /// <summary>Where the callers of the patched methods are. Reading all of the compiler would take too long.</summary>
    private static readonly Type[] Places =
    [
        typeof(Binder), typeof(OverloadResolution), typeof(MethodTypeInferrer), typeof(ConstraintsHelper), typeof(SourceNamedTypeSymbol),
        typeof(SourceMemberContainerTypeSymbol), typeof(LanguageParser), typeof(CSharpSyntaxTree), typeof(CSharpSemanticModel),
        typeof(SymbolDisplayVisitor), typeof(TypeMap), typeof(AbstractTypeMap), typeof(TypeWithAnnotations),
        typeof(PENamedTypeSymbol), typeof(PEMethodSymbol), typeof(PETypeParameterSymbol),
    ];

    private readonly HashSet<MethodBase> _done = [];

    /// <summary>For the metadata token of each method, the methods that call it.</summary>
    private readonly Lazy<Dictionary<int, List<MethodBase>>> _callers = new(FindCallers);

    public void Remove(IEnumerable<MethodBase> patched)
    {
        var clock = Stopwatch.StartNew();
        int before = _done.Count;
        foreach (MethodBase method in patched.Where(m => m.Module == typeof(Binder).Module && m.DeclaringType != typeof(SyntaxFactory)))
        {
            _done.Add(method);
            CompileCallersAgain(method);
        }

        Log.Write($"{_done.Count - before} methods to compile again, {clock.ElapsedMilliseconds} ms");
    }

    private void CompileCallersAgain(MethodBase method)
    {
        if (method.GetMethodBody()?.GetILAsByteArray() is not { Length: < MaxSize } || !_callers.Value.TryGetValue(method.MetadataToken, out List<MethodBase>? callers))
        {
            return;
        }

        foreach (MethodBase caller in callers.Where(_done.Add))
        {
            harmony.Patch(caller, prefix: new HarmonyMethod(typeof(InlinedCopies).GetMethod(nameof(Nothing), Patches.All)));
            CompileCallersAgain(caller); // it may have been copied too, with the copy in it
        }
    }

    private static void Nothing()
    {
    }

    private static Dictionary<int, List<MethodBase>> FindCallers()
    {
        var callers = new Dictionary<int, List<MethodBase>>();
        foreach (MethodBase method in Places.SelectMany(WithNested).Where(t => !t.ContainsGenericParameters).SelectMany(t => t.GetMethods(Patches.All).Concat<MethodBase>(t.GetConstructors(Patches.All).Where(c => !c.IsStatic))))
        {
            if (method.IsAbstract || method.ContainsGenericParameters || method.GetMethodBody()?.GetILAsByteArray() is not { } code)
            {
                continue;
            }

            for (int i = 0; i + 4 < code.Length; i++)
            {
                const byte Call = 0x28, CallVirtual = 0x6F, MethodTable = 0x06;
                if (code[i] is Call or CallVirtual && code[i + 4] == MethodTable)
                {
                    int token = BitConverter.ToInt32(code, i + 1);
                    if (!callers.TryGetValue(token, out List<MethodBase>? list))
                    {
                        callers[token] = list = [];
                    }

                    if (list.Count == 0 || list[list.Count - 1] != method)
                    {
                        list.Add(method);
                    }
                }
            }
        }

        return callers;

        static IEnumerable<Type> WithNested(Type type) => type.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic).SelectMany(WithNested).Prepend(type);
    }
}
