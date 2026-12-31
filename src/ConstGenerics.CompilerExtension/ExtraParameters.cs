using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Symbols;
using Microsoft.CodeAnalysis.CSharp.Symbols.Metadata.PE;

namespace ConstGenerics;

/// <summary>A type parameter that only exists in the compiled code. See <see cref="ExtraParameters"/>.</summary>
/// <param name="owner">The type or method that has it.</param>
/// <param name="ordinal">Its place, after those that are in the code.</param>
/// <param name="key">The same for calculations with the same meaning.</param>
/// <param name="calculation">The type that stands for the calculation.</param>
/// <param name="kept">What is in the compiled code: for a method that overrides one of <c>Base&lt;2></c>, that's <c>N + 2</c> and not something simpler.</param>
internal sealed class ExtraParameter(Symbol owner, int ordinal, string key, TypeSymbol calculation, TypeSymbol kept)
{
    public Symbol Owner => owner;

    public int Ordinal => ordinal;

    public string Key => key;

    public TypeSymbol Calculation => calculation;

    public TypeSymbol KeptCalculation => kept;
}

/// <summary>
/// .NET has to know the base class, the interfaces, the constraints and the structs in the fields of a type before any code runs, and it can't
/// calculate <c>N + 1</c>. So in the compiled code, the type has one more parameter for it:
/// <code>
/// class Longer&lt;int N> : Row&lt;N + 1>    // in the code
/// class Longer&lt;N, X> : Row&lt;X>       // in the compiled code, with the name Longer`1
/// new Longer&lt;5>()                   // new Longer&lt;5, 6>()
/// </code>
/// C# and the editors don't know about it. Whatever uses the type calculates <c>X</c>, so there is only one <c>Longer&lt;5></c>.
/// <para>
/// The parameter belongs to the innermost type or method whose constants are in the calculation. For the constraint
/// <c>void Read&lt;T, int N>(T row) where T : Row&lt;N + 1></c>, that's the method.
/// </para>
/// </summary>
internal static class ExtraParameters
{
    /// <summary>More than this many mean that a type needs itself with ever other constants.</summary>
    private const int MaxCount = 100;

    private const int MaxLength = 4000;

    private static readonly ConditionalWeakTable<Symbol, Result> Known = new();

    /// <summary>The extra parameters of a type or a method.</summary>
    public static ImmutableArray<ExtraParameter> Find(Symbol symbol) => FindResult(symbol).Parameters;

    /// <summary>Whether a type needs itself with ever other constants: <c>class Step&lt;int N> : INext&lt;Step&lt;N + 1>></c>.</summary>
    /// <remarks>False for the types that use such a type, as it isn't their fault.</remarks>
    public static bool IsEndless(NamedTypeSymbol type) => FindResult(type).IsEndless;

    /// <summary>What the extra parameters are for these type arguments. <c>6</c> for <c>Longer&lt;5></c>.</summary>
    public static ImmutableArray<TypeSymbol> FindArguments(Symbol symbol)
    {
        ImmutableArray<ExtraParameter> parameters = Find(symbol);
        if (parameters.IsEmpty)
        {
            return ImmutableArray<TypeSymbol>.Empty;
        }

        if (FindMarked(symbol) is { } marked)
        {
            return marked;
        }

        TypeMap? map = symbol is MethodSymbol method ? method.TypeSubstitution : ((NamedTypeSymbol)symbol).TypeSubstitution;
        return [.. parameters.Select(parameter => symbol.IsDefinition || map is null ? parameter.Calculation : map.SubstituteType(parameter.Calculation).Type)];
    }

    /// <summary>The extra parameter that stands for a calculation where the constants in it are declared, or null if there is none.</summary>
    public static ExtraParameter? FindFor(TypeSymbol calculation)
    {
        if (Read(calculation) is not { } read || FindOwner(read) is not { } owner)
        {
            return null;
        }

        string key = read.Key;
        return Find(owner).FirstOrDefault(parameter => parameter.Key == key);
    }

    /// <summary>Whether .NET can't know the type, because it is or needs a calculation without an extra parameter.</summary>
    public static bool IsUnknown(TypeSymbol type) =>
        Calculations.IsCalculation(type) ? FindFor(type) is null : type is NamedTypeSymbol { IsUnboundGenericType: false } named && HasUnknown(named);

    /// <summary>Whether an extra argument of a type or method is such a calculation.</summary>
    public static bool HasUnknown(Symbol symbol) =>
        FindArguments(symbol).Any(static argument => Calculations.IsCalculation(argument) && FindFor(argument) is null);

    /// <summary>
    /// The same type or method with these extra arguments. In a <see cref="HiddenMethod"/>, they are the type parameters of that one. C# keeps
    /// them in the modifiers of the last type argument, and it replaces type parameters there too.
    /// </summary>
    public static T Mark<T>(T symbol, IEnumerable<TypeSymbol> arguments)
        where T : Symbol
    {
        AssemblySymbol library = Find(symbol)[0].Calculation.ContainingAssembly;
        ImmutableArray<TypeWithAnnotations> own = ArgumentsOf(symbol);
        TypeWithAnnotations last = own[own.Length - 1];
        own = own.SetItem(own.Length - 1, TypeWithAnnotations.Create(last.Type, last.NullableAnnotation, [.. arguments.Select(argument => CSharpCustomModifier.CreateOptional(Constants.Make(library, "Calculated", argument)))]));
        return symbol is MethodSymbol method ? (T)(object)method.ConstructedFrom.Construct(own) : (T)(object)((NamedTypeSymbol)(object)symbol).ConstructedFrom.Construct(own, unbound: false);
    }

    public static bool IsMarked(Symbol symbol) => FindMarked(symbol) is not null;

    private static ImmutableArray<TypeSymbol>? FindMarked(Symbol symbol)
    {
        if (symbol.IsDefinition || ArgumentsOf(symbol) is not { IsDefaultOrEmpty: false } arguments || arguments[arguments.Length - 1].CustomModifiers is not { IsDefaultOrEmpty: false } modifiers)
        {
            return null;
        }

        ImmutableArray<TypeSymbol> found = [.. modifiers.Select(modifier => Signatures.Read(((CSharpCustomModifier)modifier).ModifierSymbol)).OfType<TypeSymbol>()];
        return found.IsEmpty ? null : found;
    }

    private static ImmutableArray<TypeWithAnnotations> ArgumentsOf(Symbol symbol) =>
        symbol is MethodSymbol method ? method.TypeArgumentsWithAnnotations : ((NamedTypeSymbol)symbol).TypeArgumentsWithAnnotationsNoUseSiteDiagnostics;

    private static Calculation<TypeSymbol>? Read(TypeSymbol calculation) => Calculations.Read(calculation, Calculations.TypeOf(calculation));

    /// <summary>The innermost type or method whose constants are in the calculation.</summary>
    private static Symbol? FindOwner(Calculation<TypeSymbol> calculation)
    {
        Symbol? result = null;
        foreach (Symbol owner in calculation.Parameters.Select(parameter => ((TypeParameterSymbol)parameter.Symbol).ContainingSymbol))
        {
            if (result is null || !ReferenceEquals(owner, result) && IsInside(owner, result))
            {
                result = owner;
            }
        }

        return result;

        static bool IsInside(Symbol inner, Symbol outer)
        {
            for (Symbol? container = inner.ContainingSymbol; container is not null; container = container.ContainingSymbol)
            {
                if (ReferenceEquals(container, outer))
                {
                    return true;
                }
            }

            return false;
        }
    }

    private static Result FindResult(Symbol symbol)
    {
        symbol = symbol.OriginalDefinition;
        if (!Calculations.Exist || !CanHaveParameters(symbol))
        {
            return Result.None;
        }

        if (Known.TryGetValue(symbol, out Result? known))
        {
            return known;
        }

        Result result = symbol switch
        {
            PENamedTypeSymbol or PEMethodSymbol => new Result(CompiledParameters.Read(symbol)),
            MethodSymbol method => FindForMethod(method),
            _ => FindForType((NamedTypeSymbol)symbol),
        };
        return Known.GetValue(symbol, _ => result);
    }

    /// <summary>Only those with a constant between their <c>&lt;></c> can.</summary>
    private static bool CanHaveParameters(Symbol symbol) => symbol switch
    {
        PENamedTypeSymbol or PEMethodSymbol => CompiledParameters.Exist(symbol),
        HiddenMethod or RewrittenLambdaOrLocalFunctionSymbol or NamedTypeSymbol { IsExtension: true } => false,
        MethodSymbol method => method.TypeParameters.Any(IsConstant),
        NamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Struct or TypeKind.Interface or TypeKind.Delegate } type => type.Arity > 0 && !Constants.IsInLibrary(type) && type.TypeParameters.Any(IsConstant),
        _ => false,
    };

    private static bool IsConstant(TypeParameterSymbol parameter) => parameter.ConstraintTypesNoUseSiteDiagnostics.Any(constraint => Constants.IsInterface(constraint.Type, out _));

    // ---- Methods

    private static Result FindForMethod(MethodSymbol method)
    {
        // .NET wants the same parameters in the same order as in the method that it overrides.
        if ((method.ExplicitInterfaceImplementations.FirstOrDefault() ?? (method.IsOverride ? method.OverriddenMethod : null)) is { } overridden)
        {
            return FindAsIn(overridden, method) is { } same ? new Result(MakeParameters(method, same.Select(Signatures.Simplify), same)) : new Result(ImmutableArray<ExtraParameter>.Empty) { DiffersFrom = overridden };
        }

        var found = new Scan(method);
        foreach (TypeParameterSymbol parameter in method.TypeParameters)
        {
            found.AddConstraints(parameter);
        }

        foreach (NamedTypeSymbol use in found.Uses)
        {
            found.AddCalculations(FindArguments(use));
        }

        // The order is the same in an implementation, whose constraints can have another one.
        return new Result(MakeParameters(method, found.Calculations.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => pair.Value)));
    }

    /// <summary>The calculations of another method for the type parameters of the one that overrides or implements it, as they are there. Null if some aren't calculations here.</summary>
    private static ImmutableArray<TypeSymbol>? FindAsIn(MethodSymbol overridden, MethodSymbol method)
    {
        ImmutableArray<TypeSymbol> kept = [.. Find(overridden).Select(parameter => Signatures.Replace(parameter.KeptCalculation, overridden, method))];
        ImmutableArray<TypeSymbol> calculations = [.. kept.Select(Signatures.Simplify)];
        return calculations.All(Calculations.IsCalculation) && calculations.Select(calculation => Read(calculation)!.Key).Distinct().Count() == kept.Length ? kept : null;
    }

    /// <summary>
    /// Whether .NET sees the same parameters in both. In <c>void Read&lt;T, int N>(T row) where T : Row&lt;N + K></c> of an interface, <c>K</c>
    /// belongs to the interface. For <c>K</c> 0, the implementation has no calculation.
    /// </summary>
    public static bool AreSame(MethodSymbol implementation, MethodSymbol overridden)
    {
        if (overridden.Arity == 0 || Find(overridden).IsEmpty && Find(implementation).IsEmpty)
        {
            return true;
        }

        implementation = implementation.OriginalDefinition;
        // Two arrays, because the SequenceEqual for others would be Roslyn's own, which Rider's Roslyn doesn't have.
        return FindAsIn(overridden, implementation) is { } expected
            && expected.SequenceEqual(ImmutableArray.CreateRange(Find(implementation), parameter => parameter.KeptCalculation), static (left, right) => TypeSymbol.Equals(left, right, TypeCompareKind.AllIgnoreOptions));
    }

    /// <summary>Whether this method can have as many type parameters as the one that it implements, even if C# has to add a method for that.</summary>
    public static bool CanImplement(MethodSymbol implementation, MethodSymbol overridden) => FindAsIn(overridden, implementation.OriginalDefinition) is not null;

    /// <summary>The method that this one overrides, if the calculations in the constraints aren't the same any more.</summary>
    public static MethodSymbol? FindDifferent(MethodSymbol method) => FindResult(method).DiffersFrom;

    // ---- Types

    /// <summary>
    /// If a type uses another one, it also needs the arguments for the extra parameters of that one. And they can use each other:
    /// <c>class Row&lt;int N> : ISame&lt;Row&lt;N>></c>. So this goes on until there are no new ones.
    /// </summary>
    private static Result FindForType(NamedTypeSymbol type)
    {
        var scans = new Dictionary<Symbol, Scan>(ReferenceEqualityComparer.Instance) { [type] = Scan.Of(type) };
        var waiting = new Queue<Scan>(scans.Values);
        while (waiting.Count > 0)
        {
            foreach (NamedTypeSymbol used in waiting.Dequeue().Uses.Select(use => use.OriginalDefinition))
            {
                if (!scans.ContainsKey(used) && !Known.TryGetValue(used, out _) && used is not PENamedTypeSymbol)
                {
                    Scan scan = scans[used] = Scan.Of(used);
                    waiting.Enqueue(scan);
                }
            }
        }

        bool isChanged = true;
        while (isChanged)
        {
            isChanged = false;
            foreach (Scan scan in scans.Values)
            {
                foreach (NamedTypeSymbol use in scan.Uses)
                {
                    IEnumerable<TypeSymbol> needed = scans.TryGetValue(use.OriginalDefinition, out Scan? other)
                        ? other.Calculations.Values.Select(calculation => use.IsDefinition ? calculation : use.TypeSubstitution.SubstituteType(calculation).Type)
                        : FindArguments(use);
                    isChanged |= scan.AddCalculations([.. needed]);
                    if (scan.Calculations.Count > MaxCount || scan.IsTooLong)
                    {
                        return new Result(ImmutableArray<ExtraParameter>.Empty) { IsEndless = scans.Values.Any(other => other.Uses.Any(used => ReferenceEquals(used.OriginalDefinition, type))) };
                    }
                }
            }
        }

        return new Result(MakeParameters(type, scans[type].Calculations.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => pair.Value)));
    }

    private static ImmutableArray<ExtraParameter> MakeParameters(Symbol owner, IEnumerable<TypeSymbol> calculations, ImmutableArray<TypeSymbol>? kept = null)
    {
        int arity = owner is MethodSymbol method ? method.Arity : ((NamedTypeSymbol)owner).Arity;
        return [.. calculations.Select((calculation, i) => new ExtraParameter(owner, arity + i, Read(calculation)!.Key, calculation, kept is { } types ? types[i] : Kept.Keep(calculation)))];
    }

    private sealed class Result(ImmutableArray<ExtraParameter> parameters)
    {
        public static readonly Result None = new(ImmutableArray<ExtraParameter>.Empty);

        public ImmutableArray<ExtraParameter> Parameters => parameters;

        public bool IsEndless { get; set; }

        public MethodSymbol? DiffersFrom { get; set; }
    }

    /// <summary>The calculations of a type or method in the places where .NET has to know them.</summary>
    private sealed class Scan(Symbol owner)
    {
        /// <summary>The calculations by <see cref="ExtraParameter.Key"/>.</summary>
        public Dictionary<string, TypeSymbol> Calculations { get; } = [];

        /// <summary>The types that may have extra parameters.</summary>
        public List<NamedTypeSymbol> Uses { get; } = [];

        /// <summary>A calculation with itself doubles its size each time, which would take forever before there are too many.</summary>
        public bool IsTooLong { get; private set; }

        public static Scan Of(NamedTypeSymbol type)
        {
            var scan = new Scan(type);
            scan.AddPlaces(type);
            return scan;
        }

        public void AddConstraints(TypeParameterSymbol parameter)
        {
            foreach (TypeWithAnnotations constraint in parameter.ConstraintTypesNoUseSiteDiagnostics)
            {
                Add(constraint.Type);
            }
        }

        /// <returns>Whether there is a new one that belongs to this type or method.</returns>
        public bool AddCalculations(IEnumerable<TypeSymbol> calculations)
        {
            bool isChanged = false;
            foreach (TypeSymbol calculation in calculations)
            {
                if (ConstGenerics.Calculations.IsCalculation(calculation) && Read(calculation) is { } read && ReferenceEquals(FindOwner(read), owner))
                {
                    string key = read.Key;
                    IsTooLong |= key.Length > MaxLength;
                    if (!Calculations.ContainsKey(key))
                    {
                        Calculations.Add(key, calculation);
                        isChanged = true;
                    }
                }
            }

            return isChanged;
        }

        /// <summary>Those of the types in it too: in <c>class Table&lt;int N> { class Header : Row&lt;N + 1> }</c>, the calculation belongs to <c>Table</c>.</summary>
        private void AddPlaces(NamedTypeSymbol type)
        {
            Add(type.BaseTypeNoUseSiteDiagnostics);
            foreach (NamedTypeSymbol @interface in type.InterfacesNoUseSiteDiagnostics())
            {
                Add(@interface);
            }

            foreach (TypeParameterSymbol parameter in type.TypeParameters)
            {
                AddConstraints(parameter);
            }

            foreach (Symbol member in type.GetMembersUnordered())
            {
                switch (member)
                {
                    // A field has to be as large as the struct. For a class, it's always a reference.
                    case FieldSymbol { IsConst: false } field when type.TypeKind != TypeKind.Enum && !field.Type.IsReferenceType:
                        Add(field.Type);
                        break;
                    case SynthesizedPrimaryConstructor constructor when constructor.Parameters.Any(IsStruct):
                        // Those that the members use are fields.
                        foreach (ParameterSymbol parameter in constructor.GetCapturedParameters().Keys.Where(IsStruct))
                        {
                            Add(parameter.Type);
                        }

                        break;
                    case MethodSymbol { Arity: > 0 } method:
                        foreach (TypeParameterSymbol parameter in method.TypeParameters)
                        {
                            AddConstraints(parameter);
                        }

                        break;
                }
            }

            foreach (NamedTypeSymbol nested in type.GetTypeMembersUnordered())
            {
                AddPlaces(nested);
            }

            static bool IsStruct(ParameterSymbol parameter) => !parameter.Type.IsReferenceType && ConstGenerics.Calculations.Any(parameter.Type, static part => ConstGenerics.Calculations.IsCalculation(part) || part is NamedTypeSymbol named && CanHaveParameters(named.OriginalDefinition));
        }

        private void Add(TypeSymbol? type) => ConstGenerics.Calculations.Any(type, part =>
        {
            if (ConstGenerics.Calculations.IsCalculation(part))
            {
                AddCalculations([part]);
            }
            else if (part is NamedTypeSymbol { IsUnboundGenericType: false } named)
            {
                if (IsMarked(named))
                {
                    AddCalculations(FindArguments(named));
                }
                else if (CanHaveParameters(named.OriginalDefinition))
                {
                    Uses.Add(named);
                }
            }

            return false;
        });
    }

    private sealed class ReferenceEqualityComparer : IEqualityComparer<Symbol>
    {
        public static readonly ReferenceEqualityComparer Instance = new();

        public bool Equals(Symbol x, Symbol y) => ReferenceEquals(x, y);

        public int GetHashCode(Symbol symbol) => RuntimeHelpers.GetHashCode(symbol);
    }
}
