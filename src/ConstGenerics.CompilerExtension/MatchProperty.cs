using System.Collections.Immutable;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Symbols;

namespace ConstGenerics;

/// <summary>
/// "Is it equal to <c>N</c>?", as a property that every value has. C# finds out with it which tests of a <c>switch</c> to run, in which order,
/// and which cases can't be reached. It never asks the same question twice, but it can't compare the answers for <c>N</c> and <c>5</c>.
/// </summary>
/// <param name="operation">How the value is compared: <c>&lt; N</c> is also a pattern.</param>
/// <param name="constant">The code of <c>N</c>.</param>
/// <param name="key">The same for two expressions with the same value.</param>
/// <param name="text">How the constant looks in code.</param>
internal abstract class MatchProperty(CSharpCompilation compilation, BinaryOperatorKind operation, BoundExpression constant, string key, string text) : PropertySymbol
{
    public BinaryOperatorKind Operation => operation;

    public BoundExpression Constant => constant;

    // C# writes "the pattern '{ Name: false }' is not covered". The marks are to find it there.
    private const char Mark = '\u0001';

    private readonly string _key = key;

    public override string Name { get; } = $"{Mark}{operation switch
    {
        BinaryOperatorKind.LessThan => "< ",
        BinaryOperatorKind.LessThanOrEqual => "<= ",
        BinaryOperatorKind.GreaterThan => "> ",
        BinaryOperatorKind.GreaterThanOrEqual => ">= ",
        _ => "",
    }}{text}{Mark}";

    public override Symbol ContainingSymbol => compilation.GetSpecialType(SpecialType.System_Object);

    public override TypeWithAnnotations TypeWithAnnotations => TypeWithAnnotations.Create(compilation.GetSpecialType(SpecialType.System_Boolean));

    public override Accessibility DeclaredAccessibility => Accessibility.Public;

    public override RefKind RefKind => RefKind.None;

    public override ImmutableArray<CustomModifier> RefCustomModifiers => [];

    public override ImmutableArray<ParameterSymbol> Parameters => [];

    public override ImmutableArray<PropertySymbol> ExplicitInterfaceImplementations => [];

    public override ImmutableArray<Location> Locations => [];

    public override ImmutableArray<SyntaxReference> DeclaringSyntaxReferences => [];

    public override MethodSymbol? GetMethod => null;

    public override MethodSymbol? SetMethod => null;

    public override Microsoft.Cci.CallingConvention CallingConvention => Microsoft.Cci.CallingConvention.HasThis;

    public override ObsoleteAttributeData? ObsoleteAttributeData => null;

    public override bool IsStatic => false;

    public override bool IsVirtual => false;

    public override bool IsOverride => false;

    public override bool IsAbstract => false;

    public override bool IsSealed => false;

    public override bool IsExtern => false;

    public override bool IsIndexer => false;

    public override bool IsRequired => false;

    public override bool HasSpecialName => false;

    public override bool MustCallMethodsDirectly => false;

    public override bool HasUnscopedRefAttribute => false;

    public override int TryGetOverloadResolutionPriority() => 0;

    public override bool Equals(Symbol other, TypeCompareKind compareKind) => other is MatchProperty property && property.Operation == operation && property._key == _key;

    public override int GetHashCode() => _key.GetHashCode();

    /// <summary>Changes the example in a warning from <c>{ N: false, &lt; 0: false }</c> to <c>not N and not &lt; 0</c>.</summary>
    public static string Describe(string pattern)
    {
        const string One = "\u0001([^\u0001]*)\u0001: (true|false)";
        pattern = Regex.Replace(pattern, $"{{ ({One}(?:, )?)+ }}", match => string.Join(" and ", Regex.Matches(match.Value, One).Cast<Match>().Select(Show)));
        return Regex.Replace(pattern, One, Show);

        static string Show(Match match) => match.Groups[2].Value == "true" ? match.Groups[1].Value : "not " + match.Groups[1].Value;
    }
}
