using System;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Symbols;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.PooledObjects;
using Binder = Microsoft.CodeAnalysis.CSharp.Binder;
using Tests = Microsoft.CodeAnalysis.CSharp.DecisionDagBuilder.Tests;

namespace ConstGenerics;

// N as a constant: case N:, value is N, value switch { > N => … }
internal static partial class Patches
{
    // To C#, such a pattern is a constant one whose value is bad, but without an error. That doesn't happen otherwise.

    /// <summary>What C# does with <c>5</c> in a pattern, for an <c>N</c>.</summary>
    private static bool BindPatternValue(
        Binder __instance, BoundExpression expression, TypeSymbol inputType, ExpressionSyntax patternExpression, ref bool hasErrors, BindingDiagnosticBag diagnostics,
        ref ConstantValue? constantValueOpt, ref Conversion patternExpressionConversion, ref BoundExpression __result)
    {
        if (hasErrors || inputType.IsSpanOrReadOnlySpanChar() || !FindKey(__instance.Compilation, expression, out _, out _))
        {
            return true;
        }

        TypeSymbol target = inputType.StrippedType();
        constantValueOpt = ConstantValue.Bad;
        patternExpressionConversion = Conversion.Identity;
        __result = expression;
        if (TypeSymbol.Equals(expression.Type, target, TypeCompareKind.AllIgnoreOptions))
        {
            return false;
        }

        if (Constants.CodeOf(target) != TypeCode.Empty)
        {
            __result = __instance.GenerateConversionForAssignment(target, expression, diagnostics, out patternExpressionConversion); // long is N
            hasErrors = __result.HasAnyErrors;
            return false;
        }

        patternExpressionConversion = Conversion.NoConversion;
        CompoundUseSiteInfo<AssemblySymbol> useSiteInfo = __instance.GetNewCompoundUseSiteInfo(diagnostics);
        ConstantValue? isPossible = Binder.ExpressionOfTypeMatchesPatternType(__instance.Conversions, inputType, expression.Type!, ref useSiteInfo, out _);
        diagnostics.Add(patternExpression, useSiteInfo);
        if (isPossible == ConstantValue.False || isPossible == ConstantValue.Bad)
        {
            diagnostics.Add(ErrorCode.ERR_PatternWrongType, patternExpression.Location, inputType, expression.Display);
            hasErrors = true;
        }
        else if (__instance.ShouldBlockINumberBaseConversion(patternExpressionConversion, inputType))
        {
            diagnostics.Add(ErrorCode.ERR_CannotMatchOnINumberBase, patternExpression.Location, inputType);
            hasErrors = true;
        }

        return false;
    }

    private static bool TestConstant(
        DecisionDagBuilder __instance, DecisionDagBuilder.TestInputOutputInfo inputInfo, BoundConstantPattern constant, ref DecisionDagBuilder.TestInputOutputInfo outputInfo, ref Tests __result) =>
        Test(__instance, inputInfo, constant.Syntax, BinaryOperatorKind.Equal, constant.Value, constant.ConstantValue, constant.HasErrors, ref outputInfo, ref __result);

    private static bool TestRelation(
        DecisionDagBuilder __instance, DecisionDagBuilder.TestInputOutputInfo inputInfo, BoundRelationalPattern rel, ref DecisionDagBuilder.TestInputOutputInfo outputInfo, ref Tests __result) =>
        Test(__instance, inputInfo, rel.Syntax, rel.Relation.Operator(), rel.Value, rel.ConstantValue, rel.HasErrors, ref outputInfo, ref __result);

    private static bool Test(
        DecisionDagBuilder builder, DecisionDagBuilder.TestInputOutputInfo input, SyntaxNode syntax, BinaryOperatorKind operation, BoundExpression value, ConstantValue constant, bool hasErrors,
        ref DecisionDagBuilder.TestInputOutputInfo output, ref Tests result)
    {
        if (!constant.IsBad || hasErrors || !FindKey(builder._compilation, value, out string key, out string text))
        {
            return true;
        }

        ArrayBuilder<Tests> tests = ArrayBuilder<Tests>.GetInstance(3);
        if (!TypeSymbol.Equals(input.GetInputType(), value.Type, TypeCompareKind.AllIgnoreOptions))
        {
            input = builder.MakeConvertToType(input, syntax, value.Type!, isExplicitTest: false, tests);
        }

        // Without a test for null: N can be null too.
        BoundDagTemp temp = builder.PrepareForUnionValuePropertyMatching(ref input, tests);
        output = input;
        var evaluation = new BoundDagPropertyEvaluation(syntax, Completed.Create<MatchProperty>(builder._compilation, operation, value, key, text), isLengthOrCount: false, temp);
        tests.Add(new Tests.One(evaluation));
        tests.Add(DecisionDagBuilder.MakeConstantTest(syntax, evaluation.MakeResultTemp(), ConstantValue.True));
        result = Tests.AndSequence.Create(tests);
        return false;
    }

    /// <summary>The code of such a test.</summary>
    private static bool LowerTest(LocalRewriter.PatternLocalRewriter __instance, BoundDagEvaluation evaluation, ref BoundExpression __result)
    {
        if (evaluation is not BoundDagPropertyEvaluation { Property: MatchProperty property } test)
        {
            return true;
        }

        CSharpCompilation compilation = __instance._factory.Compilation;
        BoundExpression input = __instance._tempAllocator.GetTemp(test.Input), constant = property.Constant, result;
        TypeSymbol type = constant.Type!;
        SyntaxNode syntax = test.Syntax;
        TypeSymbol boolean = compilation.GetSpecialType(SpecialType.System_Boolean);
        if (Constants.CodeOf(type) == TypeCode.Empty)
        {
            // class Setting<T, T Default>
            NamedTypeSymbol comparer = compilation.GetWellKnownType(WellKnownType.System_Collections_Generic_EqualityComparer_T).Construct(type);
            PropertySymbol instance = comparer.GetMembers("Default").OfType<PropertySymbol>().Single();
            MethodSymbol equals = comparer.GetMembers("Equals").OfType<MethodSymbol>().Single(method => method.ParameterCount == 2);
            result = __instance._factory.Call(__instance._factory.Property(null, instance), equals, input, constant);
        }
        else
        {
            result = Compare(property.Operation, input, constant);
            if (property.Operation == BinaryOperatorKind.Equal && Constants.CodeOf(type) is TypeCode.Single or TypeCode.Double)
            {
                // case double.NaN: also finds NaN
                BoundExpression areBothNaN = Combine(BinaryOperatorKind.LogicalBoolAnd, Compare(BinaryOperatorKind.NotEqual, input, input), Compare(BinaryOperatorKind.NotEqual, constant, constant));
                result = Combine(BinaryOperatorKind.LogicalBoolOr, result, areBothNaN);
            }
        }

        __result = __instance._factory.AssignmentExpression(__instance._tempAllocator.GetTemp(test.MakeResultTemp()), __instance._localRewriter.VisitExpression(result));
        return false;

        BoundExpression Compare(BinaryOperatorKind operation, BoundExpression left, BoundExpression right) => Combine(operation | KindOf(type), left, right);

        BoundExpression Combine(BinaryOperatorKind kind, BoundExpression left, BoundExpression right) =>
            MakeOperation(syntax, kind, left, right, boolean);
    }

    /// <summary>The type of the operands of <c>==</c>, <c>&lt;</c>, …</summary>
    private static BinaryOperatorKind KindOf(TypeSymbol type) => type.EnumUnderlyingTypeOrSelf().SpecialType switch
    {
        SpecialType.System_Boolean => BinaryOperatorKind.Bool,
        SpecialType.System_String => BinaryOperatorKind.String,
        SpecialType.System_UInt32 => BinaryOperatorKind.UInt,
        SpecialType.System_Int64 => BinaryOperatorKind.Long,
        SpecialType.System_UInt64 => BinaryOperatorKind.ULong,
        SpecialType.System_Single => BinaryOperatorKind.Float,
        SpecialType.System_Double => BinaryOperatorKind.Double,
        SpecialType.System_Decimal => BinaryOperatorKind.Decimal,
        _ => BinaryOperatorKind.Int,
    };

    /// <summary>Whether an expression has a value as soon as <c>N</c> has one.</summary>
    /// <param name="key">The same for two expressions with the same value.</param>
    /// <param name="text">How it looks in code.</param>
    private static bool FindKey(CSharpCompilation compilation, BoundExpression expression, out string key, out string text)
    {
        key = text = "";
        if (expression.HasAnyErrors || expression.ConstantValueOpt is not null || expression.Type is null || Constants.FindLibrary(compilation) is not { } library)
        {
            return false;
        }

        if (Calculations.FromExpression(library, expression, FindConstant) is { } calculation)
        {
            (key, text) = (calculation.Key, calculation.ToString()!);
            return true;
        }

        // class Setting<T, T Default>: its type isn't known
        if (expression is BoundPropertyAccess { ReceiverOpt.Type: TypeParameterSymbol parameter } property && IsParameterValue(property))
        {
            key = text = parameter.Name;
            return true;
        }

        return false;
    }

    // ---- value is N

    /// <summary>C# looks for a type first. <c>N</c> is one, but no value has it.</summary>
    private static bool IsValueAfterIs(Binder binder, ExpressionSyntax syntax, BindingDiagnosticBag diagnostics, ref Binder.NamespaceOrTypeOrAliasSymbolWithAnnotations result)
    {
        if (syntax is not IdentifierNameSyntax { Parent: BinaryExpressionSyntax { RawKind: (int)SyntaxKind.IsExpression } parent } name || parent.Right != syntax || s_boundName == syntax)
        {
            return false;
        }

        SyntaxNode? before = s_boundName;
        s_boundName = syntax;
        try
        {
            if (binder.BindNamespaceOrTypeOrAliasSymbol(syntax, BindingDiagnosticBag.Discarded, basesBeingResolved: null!, suppressUseSiteDiagnostics: true).Symbol is not TypeParameterSymbol parameter
                || FindDeclaration(parameter) is null)
            {
                return false;
            }
        }
        finally
        {
            s_boundName = before;
        }

        diagnostics.Add(ErrorCode.ERR_SingleTypeNameNotFound, syntax.Location, name.Identifier.ValueText); // C# asks for a constant then
        result = Binder.NamespaceOrTypeOrAliasSymbolWithAnnotations.CreateUnannotated(false, binder.CreateErrorType(name.Identifier.ValueText));
        return true;
    }

    // ---- goto case N;

    private static bool GoToConstant(SwitchBinder __instance, GotoStatementSyntax node, Binder gotoBinder, ref BoundStatement __result)
    {
        if (node.Expression is not { } expression || node.HasErrors
            || gotoBinder.BindValue(expression, BindingDiagnosticBag.Discarded, Binder.BindValueKind.RValue) is var value && !FindKey(__instance.Compilation, value, out string key, out _))
        {
            return true;
        }

        foreach (SourceLabelSymbol label in __instance.Labels.OfType<SourceLabelSymbol>())
        {
            if (label.IdentifierNodeOrToken.AsNode() is CaseSwitchLabelSyntax @case
                && FindKey(__instance.Compilation, gotoBinder.BindTypeOrRValue(@case.Value, BindingDiagnosticBag.Discarded), out string other, out _) && other == key)
            {
                __result = new BoundGotoStatement(node, label, value, labelExpressionOpt: null);
                return false;
            }
        }

        return true;
    }
}
