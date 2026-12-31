using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Emit;
using Microsoft.CodeAnalysis.CSharp.Symbols;
using Microsoft.CodeAnalysis.PooledObjects;
using Roslyn.Utilities;
using Calculation = ConstGenerics.Calculation<Microsoft.CodeAnalysis.CSharp.Symbols.TypeSymbol>;

namespace ConstGenerics;

/// <summary>
/// Has the code of a method that uses calculated constants. .NET doesn't know that <c>Matrix&lt;Rows + 1&gt;</c> is <c>Matrix&lt;3&gt;</c> for
/// 2 rows. So <c>Matrix&lt;Rows + 1&gt; AddRow() { … }</c> compiles as
/// <code>
/// object AddRow() => AddRow|1&lt;Rows + 1&gt;(); // Method&lt;…&gt; of the runtime library finds AddRow|1&lt;3&gt;
/// Matrix&lt;X&gt; AddRow|1&lt;X&gt;() { … }
/// </code>
/// </summary>
internal abstract class HiddenMethod : RewrittenMethodSymbol
{
    private static readonly FieldInfo TypeParametersField = typeof(RewrittenMethodSymbol).GetField("_typeParameters", Patches.All)!;

    private static readonly FieldInfo TypeMapField = typeof(RewrittenMethodSymbol).GetField("_typeMap", Patches.All)!;

    /// <summary>For the type map of each hidden method, and those of the generic local functions in it, that method.</summary>
    private static readonly ConditionalWeakTable<AbstractTypeMap, HiddenMethod> Maps = new();

    private readonly Dictionary<string, TypeParameterSymbol> _parameters = [];

    private readonly Dictionary<TypeParameterSymbol, Calculation> _calculations = [];

    /// <summary>Always the same: C# looks up what a lambda captures by its identity.</summary>
    private ParameterSymbol? _this;

    private bool _isComplete;

    private readonly AssemblySymbol _library;

    /// <param name="library">The runtime library.</param>
    /// <param name="number">Makes the name unique in the type.</param>
    /// <param name="hidden">If this only converts structs from and to <c>object</c>, the method that it calls then.</param>
    protected HiddenMethod(AssemblySymbol library, MethodSymbol original, int number, HiddenMethod? hidden)
        : base(original, TypeMap.Empty, original.TypeParameters)
    {
        _library = library;
        Number = number;
        Name = $"<{original.Name}>|{number}";
        if (original.Arity == 0)
        {
            // C# has the same map for all of these.
            TypeMapField.SetValue(this, new TypeMap(ImmutableArray<TypeParameterSymbol>.Empty, ImmutableArray<TypeWithAnnotations>.Empty));
        }

        Maps.Add(TypeMap, this);
        if (hidden is not null)
        {
            // In the same order, because the type arguments are the same.
            foreach (TypeParameterSymbol parameter in hidden.TypeParameters.Skip(original.Arity))
            {
                Calculation calculation = hidden._calculations[parameter];
                TypeParameterSymbol own = AddParameter(calculation);
                _parameters.Add(calculation.Key, own);
                _calculations.Add(own, calculation);
            }

            _isComplete = true;
        }

        Target = hidden;
    }

    public int Number { get; }

    /// <summary>For a method that only converts structs from and to <c>object</c>: the one that it calls.</summary>
    public HiddenMethod? Target { get; }

    /// <summary>Set if something can't be compiled.</summary>
    public string? Error { get; private set; }

    public override string Name { get; }

    public override Symbol ContainingSymbol => UnderlyingMethod.ContainingSymbol;

    public override Symbol? AssociatedSymbol => null;

    public override MethodKind MethodKind => MethodKind.Ordinary;

    public override Accessibility DeclaredAccessibility => Accessibility.Private;

    public override int Arity => TypeParameters.Length;

    public override bool IsGenericMethod => true;

    public override bool IsImplicitlyDeclared => true;

    public override bool IsExtensionMethod => false;

    public override bool IsVirtual => false;

    public override bool IsOverride => false;

    public override bool IsAbstract => false;

    public override bool IsSealed => false;

    public override bool IsExtern => false;

    public override bool IsMetadataFinal => false;

    public override bool IsExternal => false;

    public override bool HasSpecialName => false;

    public override bool HasRuntimeSpecialName => false;

    public override bool IsAccessCheckedOnOverride => false;

    public override Microsoft.Cci.CallingConvention CallingConvention => Microsoft.Cci.CallingConvention.Generic | (IsStatic ? 0 : Microsoft.Cci.CallingConvention.HasThis);

    public override bool IsMetadataVirtual(ModuleSymbol? context, bool ignoreInterfaceImplementationChanges = false) => false;

    public override bool IsMetadataNewSlot(ModuleSymbol? context, bool ignoreInterfaceImplementationChanges = false) => false;

    public override DllImportData? GetDllImportData() => null;

    /// <summary>The method that a type map or a type parameter belongs to.</summary>
    public static HiddenMethod? Find(AbstractTypeMap map) => Maps.TryGetValue(map, out HiddenMethod? found) ? found : null;

    public static HiddenMethod? Find(TypeSymbol? type) => (type as TypeParameterSymbol)?.ContainingSymbol as HiddenMethod;

    /// <summary>A generic local function has a map of its own.</summary>
    public void Add(TypeMap map)
    {
        if (Find(map) is null)
        {
            Maps.Add(map, this);
        }
    }

    /// <summary>What an added type parameter stands for, with the type parameters of this method.</summary>
    public Calculation? GetCalculation(TypeParameterSymbol parameter) => _calculations.TryGetValue(parameter, out Calculation? found) ? found : null;

    /// <summary>The type parameter that stands for a calculation. This adds one if there is none.</summary>
    public TypeSymbol? GetParameter(Calculation calculation)
    {
        if (!_parameters.TryGetValue(calculation.Key, out TypeParameterSymbol? parameter))
        {
            if (_isComplete)
            {
                return null;
            }

            _parameters[calculation.Key] = parameter = AddParameter(calculation);
            _calculations[parameter] = calculation;
        }

        return parameter;
    }

    /// <summary>After this, there are no more type parameters.</summary>
    public void Complete()
    {
        _isComplete = true;
        foreach (Calculation calculation in _calculations.Values)
        {
            foreach (TypeParameterSymbol parameter in calculation.Parameters.Select(p => (TypeParameterSymbol)p.Symbol))
            {
                if (parameter.ContainingSymbol is MethodSymbol method && method != this)
                {
                    Error ??= $"'{calculation}' uses a parameter of the local function '{method.Name}'. That only works for the parameters of methods and types, so make '{method.Name}' a method";
                }
            }
        }
    }

    /// <summary>This method for the type parameters of the original one: <c>AddRow|1&lt;Rows + 1&gt;</c></summary>
    public MethodSymbol Construct()
    {
        HiddenMethod source = Target ?? this;
        var original = new TypeMap(source.TypeParameters.Take(UnderlyingMethod.Arity).ToImmutableArray(), UnderlyingMethod.TypeParameters);
        return Construct(
        [
            .. UnderlyingMethod.TypeParameters.Select(p => TypeWithAnnotations.Create(p)),
            .. source.TypeParameters.Skip(UnderlyingMethod.Arity).Select(p => TypeWithAnnotations.Create(original.SubstituteType(Calculations.Write(_library, source._calculations[p])).Type)),
        ]);
    }

    public override bool TryGetThisParameter(out ParameterSymbol? thisParameter)
    {
        thisParameter = IsStatic ? null : _this ??= new ThisParameterSymbol(this);
        return true;
    }

    public override ImmutableArray<ParameterSymbol> MakeParameters() =>
        [.. UnderlyingMethod.Parameters.Select(p => (ParameterSymbol)new Parameter(this, p))];

    public override int TryGetOverloadResolutionPriority() => 0;

    /// <summary>The attributes stay at the original. A test framework shouldn't find two tests.</summary>
    public override IEnumerable<CSharpAttributeData> GetCustomAttributesToEmit(PEModuleBuilder moduleBuilder) => [];

    public override void AddSynthesizedAttributes(PEModuleBuilder moduleBuilder, ref ArrayBuilder<CSharpAttributeData> attributes)
    {
    }

    private TypeParameterSymbol AddParameter(Calculation calculation)
    {
        var parameter = new TypeParameter(this, TypeParameters.Length, Constants.Make(_library, "IConst", calculation.Type));
        TypeParametersField.SetValue(this, TypeParameters.Add(parameter));
        return parameter;
    }

    /// <summary><c>where X1 : struct, IConst&lt;int&gt;</c></summary>
    private sealed class TypeParameter(HiddenMethod method, int ordinal, NamedTypeSymbol constraint) : TypeParameterSymbol
    {
        public override string Name => "X" + (ordinal + 1);

        public override int Ordinal => ordinal;

        public override TypeParameterKind TypeParameterKind => TypeParameterKind.Method;

        public override Symbol ContainingSymbol => method;

        public override bool HasValueTypeConstraint => true;

        public override bool HasConstructorConstraint => false;

        public override bool HasReferenceTypeConstraint => false;

        public override bool HasNotNullConstraint => false;

        public override bool HasUnmanagedTypeConstraint => false;

        public override bool AllowsRefLikeType => false;

        public override bool IsReferenceTypeFromConstraintTypes => false;

        public override bool IsValueTypeFromConstraintTypes => false;

        public override bool? ReferenceTypeConstraintIsNullable => false;

        public override bool? IsNotNullable => true;

        public override VarianceKind Variance => VarianceKind.None;

        public override ImmutableArray<Location> Locations => [];

        public override ImmutableArray<SyntaxReference> DeclaringSyntaxReferences => [];

        public override void EnsureAllConstraintsAreResolved()
        {
        }

        public override ImmutableArray<TypeWithAnnotations> GetConstraintTypes(ConsList<TypeParameterSymbol> inProgress) => [TypeWithAnnotations.Create(constraint)];

        public override ImmutableArray<NamedTypeSymbol> GetInterfaces(ConsList<TypeParameterSymbol> inProgress) => [constraint];

        public override NamedTypeSymbol GetEffectiveBaseClass(ConsList<TypeParameterSymbol> inProgress) => constraint.ContainingAssembly.GetSpecialType(SpecialType.System_ValueType);

        public override TypeSymbol GetDeducedBaseType(ConsList<TypeParameterSymbol> inProgress) => GetEffectiveBaseClass(inProgress);
    }

    private sealed class Parameter(HiddenMethod method, ParameterSymbol original) : RewrittenMethodParameterSymbolBase(method, original)
    {
        public override IEnumerable<CSharpAttributeData> GetCustomAttributesToEmit(PEModuleBuilder moduleBuilder) => [];

        public override void AddSynthesizedAttributes(PEModuleBuilder moduleBuilder, ref ArrayBuilder<CSharpAttributeData> attributes)
        {
        }
    }
}
