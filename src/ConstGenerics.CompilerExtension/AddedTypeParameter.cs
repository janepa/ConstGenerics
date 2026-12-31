using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Symbols;
using Roslyn.Utilities;

namespace ConstGenerics;

/// <summary>A type parameter for a calculated constant, which isn't in the code: <c>where X : struct, IConst&lt;int></c></summary>
/// <param name="owner">The type or method that has it.</param>
internal sealed class AddedTypeParameter(Symbol owner, int ordinal, string name, NamedTypeSymbol constraint) : TypeParameterSymbol
{
    public override string Name => name;

    public override int Ordinal => ordinal;

    public override TypeParameterKind TypeParameterKind => owner is MethodSymbol ? TypeParameterKind.Method : TypeParameterKind.Type;

    public override Symbol ContainingSymbol => owner;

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
