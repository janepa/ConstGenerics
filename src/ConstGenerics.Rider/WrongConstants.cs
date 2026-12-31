using System;
using System.Collections.Generic;
using System.Linq;
using JetBrains.Application.Parts;
using JetBrains.DocumentModel;
using JetBrains.ReSharper.Daemon.CSharp.Errors;
using JetBrains.ReSharper.Feature.Services.Daemon;
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Psi.CSharp;
using JetBrains.ReSharper.Psi.CSharp.Tree;
using JetBrains.ReSharper.Psi.CSharp.Util;
using JetBrains.ReSharper.Psi.Tree;
using JetBrains.ReSharper.Psi.Util;

namespace ConstGenerics.Rider;

/// <summary>CG0002: an argument that doesn't fit its parameter, with the texts of the compiler extension (<c>Patches.Messages.cs</c>).</summary>
[StaticSeverityHighlighting(Severity.ERROR, typeof(CSharpErrors), OverlapResolve = OverlapResolveKind.ERROR)]
public sealed class WrongConstantError(ITypeUsage argument, string message) : IHighlighting
{
    public string ToolTip => message;

    public string ErrorStripeToolTip => message;

    public bool IsValid() => argument.IsValid();

    public DocumentRange CalculateRange() => argument.GetDocumentRange();
}

/// <summary>CG0006: a calculation in a base class or in a constraint, with the text of the compiler extension (<c>Patches.Checks.cs</c>).</summary>
[ElementProblemAnalyzer(Instantiation.DemandAnyThreadSafe, typeof(IExtendsList), typeof(ITypeConstraint), HighlightingTypes = [typeof(WrongConstantError)])]
public sealed class WrongCalculations : ElementProblemAnalyzer<ICSharpTreeNode>
{
    protected override void Run(ICSharpTreeNode element, ElementProblemAnalyzerData data, IHighlightingConsumer consumer)
    {
        (IEnumerable<ITypeUsage> types, string place) = element switch
        {
            IExtendsList list => (list.ExtendedTypes.Select(type => type.TypeUsage), "a base class or an interface"),
            ITypeConstraint constraint => ([constraint.TypeUsage], "a constraint"),
            _ => ([], ""),
        };
        foreach (ITypeUsage type in types)
        {
            if (type is not null && IsCalculated(CSharpTypeFactory.CreateType(type)))
            {
                consumer.AddHighlighting(new WrongConstantError(type, $"'{ConstantText.Show(CSharpTypeFactory.CreateType(type))}' has a calculated constant, so it can't be {place}"));
            }
        }
    }

    private static bool IsCalculated(IType type) =>
        Calculations.IsCalculation(type) || type is IDeclaredType declared && declared.GetSubstitution() is var substitution && substitution.Domain.Any(parameter => IsCalculated(substitution[parameter]));
}

/// <summary>Finds the arguments that don't fit. Rider's own errors about them would talk about the types of the runtime library.</summary>
[ElementProblemAnalyzer(Instantiation.DemandAnyThreadSafe, typeof(ITypeArgumentList), HighlightingTypes = [typeof(WrongConstantError)])]
public sealed class WrongConstants : ElementProblemAnalyzer<ITypeArgumentList>
{
    protected override void Run(ITypeArgumentList element, ElementProblemAnalyzerData data, IHighlightingConsumer consumer)
    {
        foreach ((ITypeUsage argument, string message) in Find(element))
        {
            consumer.AddHighlighting(new WrongConstantError(argument, message));
        }

        IList<ITypeUsage?> arguments = element.TypeArgumentNodes;
        for (int i = 0; i < arguments.Count; i++)
        {
            if (arguments[i] is { } argument && IsMissingNullable(element, i, argument))
            {
                consumer.AddHighlighting(new NullAsNonNullableWarning(argument));
            }
        }
    }

    /// <summary>The <c>null</c> of <c>Container&lt;object, null&gt;</c>, which should be <c>Container&lt;object?, null&gt;</c>.</summary>
    private static bool IsMissingNullable(ITypeArgumentList list, int index, ITypeUsage argument) =>
        EnginePatches.FindConstant(argument) is { } constant
        && Constants.TryDecode(constant, out object value, out _) && (value == Constants.Null || value == Constants.Default)
        && EnginePatches.FindTarget(list, index, constant) is { } target
        && target.IsReferenceType() && target.NullableAnnotation.IsAnyNotNullable()
        && NullableContextUtil.AreWarningsEnabledAtStartOffset(argument);

    internal static IEnumerable<(ITypeUsage Argument, string Message)> Find(ITypeArgumentList list)
    {
        IList<ITypeUsage?> arguments = list.TypeArgumentNodes;
        for (int i = 0; i < arguments.Count; i++)
        {
            if (arguments[i] is { } argument && Check(list, i, argument) is { } message)
            {
                yield return (argument, message);
            }
        }
    }

    private static string? Check(ITypeArgumentList list, int index, ITypeUsage argument)
    {
        IType? constant = EnginePatches.FindConstant(argument);
        if (constant is null && EnginePatches.FindExpression(argument) is { } expression)
        {
            return expression.Type().IsUnknown ? null : "A constant value is expected"; // it has an error of its own if its type isn't known
        }

        if (EnginePatches.FindParameter(list, index, constant) is not var (parameter, substitution))
        {
            return null;
        }

        string name = parameter.ShortName;
        IType? target = EnginePatches.FindTarget(list, parameter, substitution);
        if (constant is not null && constant.GetTypeElement() is not ITypeParameter) // N + 1 - 1 is N
        {
            Constants.TryDecode(constant, out object value, out _);
            return Calculations.IsCalculation(constant) && Calculations.IsImpossible(constant)
                    ? $"'{ConstantText.Of(constant)}' has no value: it divides by zero, or the result is too large for its type"
                : target is null ? $"'{name}' of '{parameter.Owner?.ShortName}' is a type, so it can't be {ConstantText.Of(constant)}"
                : target.IsUnknown ? null
                : target.GetTypeElement() is ITypeParameter unknown && value == Constants.Default ? $"'default' needs a known type, and '{unknown.ShortName}' isn't known here"
                : Constants.ConvertTo(list.GetPsiModule(), constant, target) is null
                    ? $"'{name}' is a constant of type '{ConstantText.Show(target)}', so it can't be {ConstantText.Of(constant)}"
                    : null;
        }

        IType type = constant ?? CSharpTypeFactory.CreateType(argument);
        return target is null || target.IsUnknown || type.IsUnknown || !type.IsResolved
            || type.GetTypeElement() is ITypeParameter own && EnginePatches.FindType(own) is { } ownType && Equals(ownType.GetTypeElement(), target.GetTypeElement())
                ? null
                : $"'{name}' needs a constant of type '{ConstantText.Show(target)}', but '{ConstantText.Show(type)}' is a type";
    }
}
