using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Symbols;

namespace ConstGenerics;

/// <summary>Moves the code of a method to a <see cref="HiddenMethod"/>. <c>ExtensionMethodBodyRewriter</c> of C# does the same for extension members.</summary>
internal sealed class BodyMover : BoundTreeToDifferentEnclosingContextRewriter
{
    private readonly HiddenMethod _target;

    /// <summary>The new parameters, lambdas and local functions.</summary>
    private readonly Dictionary<Symbol, Symbol> _symbols = [];

    private RewrittenMethodSymbol _method;

    private BodyMover(HiddenMethod target)
    {
        _method = _target = target;
        AddParameters(target.UnderlyingMethod, target);
        HiddenMethod.LoadConstraints(target);
    }

    public override TypeMap TypeMap => _method.TypeMap;

    public override MethodSymbol CurrentMethod => _method;

    public override bool EnforceAccurateContainerForLocals => true;

    public static BoundStatement Move(BoundStatement body, HiddenMethod target)
    {
        var result = (BoundStatement)new BodyMover(target).Visit(body)!;
        target.Complete();
        return result;
    }

    public override ParameterSymbol VisitParameterSymbol(ParameterSymbol symbol) => _symbols.TryGetValue(symbol, out Symbol? found) ? (ParameterSymbol)found : symbol;

    public override BoundNode? VisitLambda(BoundLambda node)
    {
        RewrittenLambdaOrLocalFunctionSymbol lambda = Add(node.Symbol);
        var body = (BoundBlock)VisitInside(lambda, node.Body)!;
        return node.Update(node.UnboundLambda, lambda, body, node.Diagnostics, node.Binder, VisitType(node.Type));
    }

    public override BoundNode? VisitLocalFunctionStatement(BoundLocalFunctionStatement node)
    {
        var function = (RewrittenLambdaOrLocalFunctionSymbol)_symbols[node.Symbol];
        return node.Update(function, (BoundBlock?)VisitInside(function, node.BlockBody), (BoundBlock?)VisitInside(function, node.ExpressionBody));
    }

    public override BoundNode VisitBlock(BoundBlock node)
    {
        foreach (MethodSymbol function in node.LocalFunctions)
        {
            Add(function);
        }

        return base.VisitBlock(node);
    }

    public override ImmutableArray<MethodSymbol> VisitDeclaredLocalFunctions(ImmutableArray<MethodSymbol> localFunctions) => [.. localFunctions.Select(function => (MethodSymbol)_symbols[function])];

    public override MethodSymbol? VisitMethodSymbol(MethodSymbol? method) =>
        FindMethod(method) is { } result ? result.Arity > 0 ? Emission.AddParametersOfHiddenMethod(result, TypeMap) : result : null;

    private MethodSymbol? FindMethod(MethodSymbol? method) => method?.MethodKind switch
    {
        MethodKind.AnonymousFunction => (MethodSymbol)_symbols[method],
        MethodKind.LocalFunction when method.IsDefinition => (MethodSymbol)_symbols[method],
        MethodKind.LocalFunction => ((MethodSymbol)_symbols[method.OriginalDefinition]).ConstructIfGeneric(TypeMap.SubstituteTypes(method.TypeArgumentsWithAnnotations)),
        _ => base.VisitMethodSymbol(method),
    };

    private RewrittenLambdaOrLocalFunctionSymbol Add(MethodSymbol function)
    {
        var result = new RewrittenLambdaOrLocalFunctionSymbol(function, _method);
        _target.Add(result.TypeMap);
        _symbols[function] = result;
        AddParameters(function, result);
        HiddenMethod.LoadConstraints(result);
        return result;
    }

    private void AddParameters(MethodSymbol from, RewrittenMethodSymbol to)
    {
        for (int i = 0; i < from.ParameterCount; i++)
        {
            _symbols[from.Parameters[i]] = to.Parameters[i];
        }
    }

    private BoundNode? VisitInside(RewrittenMethodSymbol function, BoundNode? body)
    {
        RewrittenMethodSymbol before = _method;
        _method = function;
        BoundNode? result = Visit(body);
        _method = before;
        return result;
    }
}
