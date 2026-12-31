using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Symbols;

namespace ConstGenerics;

/// <summary>
/// Finds recursion that never ends: <c>int Sum&lt;int N&gt;() => N + Sum&lt;N - 1&gt;()</c>. For this it follows the calls, with the constants that
/// they have, up to a maximum depth. It only follows calls that surely happen. Whether <c>if (text.Length > 3) Next&lt;N + 1&gt;();</c> ends
/// only shows when the program runs.
/// </summary>
internal sealed class Recursion
{
    /// <summary>Such a recursion that does end still works at run time.</summary>
    public const int MaximumDepth = 10_000;

    /// <summary>
    /// How deep types may be nested, such as in <c>List&lt;List&lt;T>></c> or <c>N / 2 / 2 / 2</c>. If they get larger with each call, then checking
    /// them takes too long. For <c>Next&lt;N / 2>()</c> this isn't a problem, because <c>N</c> is known wherever something calls the method.
    /// </summary>
    private const int MaximumNesting = 100;

    private static readonly ConditionalWeakTable<CSharpCompilation, Recursion> All = new();

    private readonly AssemblySymbol _library;

    /// <summary>The code of a method or, for a type, that of its static fields.</summary>
    private readonly ConcurrentDictionary<Symbol, ImmutableArray<BoundNode>> _code = new();

    /// <summary>What was found out about a method with its constants.</summary>
    private readonly ConcurrentDictionary<Symbol, Result> _results = new();

    private Recursion(AssemblySymbol library) => _library = library;

    /// <summary>Checks all calls in some code.</summary>
    public static void Check(CSharpCompilation compilation, BoundNode code, MethodSymbol container, DiagnosticBag diagnostics)
    {
        if (Calculations.Exist && Constants.FindLibrary(compilation) is { } library)
        {
            new Calls(All.GetValue(compilation, _ => new Recursion(library)), container, diagnostics).Visit(code);
        }
    }

    /// <summary>What a method calls in any case.</summary>
    private Result Follow(Symbol start)
    {
        if (_results.TryGetValue(start, out Result? known))
        {
            return known;
        }

        var path = new Stack<(Symbol Symbol, Queue<Symbol> Calls)>();
        var visited = new HashSet<Symbol>();
        Enter(start);
        while (path.Count > 0)
        {
            (Symbol symbol, Queue<Symbol> calls) = path.Peek();
            if (calls.Count == 0)
            {
                path.Pop();
                _results.TryAdd(symbol, Result.Ends);
            }
            else if (calls.Dequeue() is var next && _results.TryGetValue(next, out Result? result))
            {
                if (result != Result.Ends)
                {
                    return _results[start] = result;
                }
            }
            else if (FindUnknown(next) is { } unknown)
            {
                return _results[start] = new Result(unknown, symbol, []);
            }
            else if (IsTooComplex(next))
            {
                visited.Add(next);
            }
            else if (path.Count == MaximumDepth)
            {
                return _results[start] = new Result(null, null, [.. path.Select(item => item.Symbol).Reverse()]);
            }
            else if (visited.Add(next))
            {
                Enter(next);
            }
        }

        return Result.Ends;

        void Enter(Symbol symbol) => path.Push((symbol, new CertainCalls(this, symbol).Find()));
    }

    public static string Explain(string calculation) => $"'{calculation}' has no value: it divides by zero, or the result is too large for its type";

    private static bool IsTooComplex(Symbol symbol)
    {
        return IsDeep(symbol as TypeSymbol ?? symbol.ContainingType, 0) || symbol is MethodSymbol method && method.TypeArgumentsWithAnnotations.Any(static argument => IsDeep(argument.Type, 0));

        static bool IsDeep(TypeSymbol type, int depth)
        {
            if (depth > MaximumNesting)
            {
                return true;
            }

            if (Constants.TryDecode(type, out object? value, out _))
            {
                return value is string { Length: > 1000 };
            }

            // A * B + 1 can double with each call, so these reach the limit sooner.
            int next = depth + (Calculations.IsCalculation(type) ? 5 : 1);

            return type switch
            {
                ArrayTypeSymbol array => IsDeep(array.ElementType, next),
                PointerTypeSymbol pointer => IsDeep(pointer.PointedAtType, next),
                NamedTypeSymbol named => named.ContainingType is { } container && IsDeep(container, next)
                    || named.TypeArgumentsWithAnnotationsNoUseSiteDiagnostics.Any(argument => IsDeep(argument.Type, next)),
                _ => false,
            };
        }
    }

    /// <summary><c>10 / 0</c>: a calculation that has no result.</summary>
    private static string? FindUnknown(Symbol symbol)
    {
        string? found = null;
        (symbol as TypeSymbol ?? symbol.ContainingType).VisitType((type, _, _) => Look(type), 0);
        foreach (TypeWithAnnotations argument in (symbol as MethodSymbol)?.TypeArgumentsWithAnnotations ?? [])
        {
            argument.Type.VisitType((type, _, _) => Look(type), 0);
        }

        if (symbol is MethodSymbol { Arity: > 0 } method)
        {
            _ = ExtraParameters.FindArguments(method).Any(Look);
        }

        return found;

        bool Look(TypeSymbol type)
        {
            if (found is null && Calculations.IsCalculation(type) && Calculations.Read(type, Calculations.TypeOf(type)) is { IsImpossible: true } calculation)
            {
                found = calculation.ToString();
            }

            // new A<0>() if its base class is B<10 / N>
            if (found is null && type is NamedTypeSymbol { IsUnboundGenericType: false } named)
            {
                _ = ExtraParameters.FindArguments(named).Any(Look);
            }

            return found is not null;
        }
    }

    /// <summary>The code of a method. It's empty if there is none, or if it can't lead to other constants.</summary>
    private ImmutableArray<BoundNode> GetCode(Symbol definition) => _code.GetOrAdd(definition, symbol =>
    {
        NamedTypeSymbol? type = symbol as NamedTypeSymbol ?? symbol.ContainingType;
        if (!HasConstants(symbol) || symbol is SourceDelegateMethodSymbol || symbol.DeclaringCompilation is not { } compilation)
        {
            return [];
        }

        ImmutableArray<BoundNode>.Builder parts = ImmutableArray.CreateBuilder<BoundNode>();
        if (symbol is MethodSymbol method)
        {
            BoundNode? body = method is SourceMemberMethodSymbol { IsExtern: false, IsImplicitlyDeclared: false } source && source.TryGetBodyBinder() is { } binder ? binder.BindMethodBody(source.SyntaxNode, BindingDiagnosticBag.Discarded) : null;
            if (method.MethodKind == MethodKind.Constructor && !CallsOther(body, type))
            {
                AddInitializers((type as SourceMemberContainerTypeSymbol)?.InstanceInitializers);
            }

            // The code of an iterator runs later.
            if (body is not null && !method.IsIterator)
            {
                parts.Add(body);
            }
        }
        else
        {
            AddInitializers((type as SourceMemberContainerTypeSymbol)?.StaticInitializers);
            if (type.StaticConstructors.FirstOrDefault() is SourceMemberMethodSymbol constructor && constructor.TryGetBodyBinder() is { } binder)
            {
                parts.Add(binder.BindMethodBody(constructor.SyntaxNode, BindingDiagnosticBag.Discarded));
            }
        }

        return parts.ToImmutable();

        void AddInitializers(ImmutableArray<ImmutableArray<FieldOrPropertyInitializer>>? initializers)
        {
            if (initializers is { IsDefaultOrEmpty: false } list)
            {
                parts.AddRange(Binder.BindFieldInitializers(compilation, scriptInitializerOpt: null, list, BindingDiagnosticBag.Discarded, out _));
            }
        }

        // : this(…)
        static bool CallsOther(BoundNode? body, NamedTypeSymbol type) =>
            body is BoundConstructorMethodBody { Initializer: BoundExpressionStatement { Expression: BoundCall { Method: var other } } } && TypeSymbol.Equals(other.ContainingType, type, TypeCompareKind.AllIgnoreOptions);
    });

    /// <summary>Whether a method or its type has a parameter <c>int N</c>.</summary>
    private static bool HasConstants(Symbol symbol)
    {
        for (Symbol? container = symbol; container is MethodSymbol or NamedTypeSymbol; container = container.ContainingSymbol)
        {
            ImmutableArray<TypeParameterSymbol> parameters = container is MethodSymbol method ? method.TypeParameters : ((NamedTypeSymbol)container).TypeParameters;
            if (parameters.Any(static parameter => parameter.ConstraintTypesNoUseSiteDiagnostics.Any(static type => Constants.IsInterface(type.Type, out _))))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The method that this code calls, or the type whose static fields it uses.</summary>
    private static Symbol? FindCall(BoundNode? node)
    {
        switch (node)
        {
            case BoundCall call:
                return IsCertain(call.Method, call.ReceiverOpt);
            case BoundObjectCreationExpression creation:
                return creation.Constructor;
            case BoundPropertyAccess property when !Patches.IsParameterValue(property):
                return IsCertain(property.PropertySymbol.GetOwnOrInheritedGetMethod(), property.ReceiverOpt);
            case BoundIndexerAccess indexer:
                return IsCertain(indexer.Indexer.GetOwnOrInheritedGetMethod(), indexer.ReceiverOpt);
            case BoundFieldAccess { FieldSymbol: { IsStatic: true, IsConst: false, ContainingType: var type } }:
                return type;
            default:
                return null;
        }

        static Symbol? IsCertain(MethodSymbol? method, BoundExpression? receiver) => method switch
        {
            null => null,
            _ when method.OriginalDefinition is SourcePropertyAccessorSymbol { IsAutoPropertyAccessor: true } => method.IsStatic ? method.ContainingType : null,
            _ when method.IsAbstract || (method.IsVirtual || method.IsOverride) && receiver is not BoundBaseReference && method.ContainingType is { IsSealed: false, IsReferenceType: true } => null, // it may be another method
            _ => method,
        };
    }

    /// <summary>What happens after a call.</summary>
    /// <param name="unknown">A calculation that has no result.</param>
    /// <param name="in">The method that has it.</param>
    /// <param name="path">If it doesn't end, the methods that it calls.</param>
    private sealed class Result(string? unknown, Symbol? @in, ImmutableArray<Symbol> path)
    {
        public static readonly Result Ends = new(null, null, []);

        public string? Unknown => unknown;

        public Symbol? In => @in;

        public ImmutableArray<Symbol> Path => path;
    }

    /// <summary>All calls in some code, to report those that never end.</summary>
    private sealed class Calls(Recursion recursion, MethodSymbol container, DiagnosticBag diagnostics) : BoundTreeWalkerWithStackGuard
    {
        /// <summary>One error is enough for a line such as <c>new A&lt;0&gt;().Next().Next()</c>.</summary>
        private readonly HashSet<string> _reported = [];

        public override BoundNode? Visit(BoundNode? node)
        {
            if (node is BoundExpression { HasErrors: false } expression)
            {
                Check(expression);
            }

            return base.Visit(node);
        }

        private void Check(BoundExpression node)
        {
            Symbol? target = FindCall(node);
            string? unknown = (node.Type is null ? null : FindUnknown(node.Type)) ?? (target is null ? null : FindUnknown(target));
            if (unknown is not null)
            {
                Report(node, Diagnostics.WrongConstant, unknown, Explain(unknown));
                return;
            }

            if (target is null || !HasConstants(target.OriginalDefinition) || target.Equals(container.ContainingType))
            {
                return;
            }

            Result result = recursion.Follow(target);
            if (result.Unknown is not null)
            {
                Report(node, Diagnostics.WrongConstant, result.Unknown, $"'{Show(result.In!)}' uses '{result.Unknown}', which has no value: it divides by zero, or the result is too large for its type");
            }
            else if (!result.Path.IsEmpty && IsPlace(target, result))
            {
                Symbol[] first = [.. result.Path.Take(3)];
                Report(node, Diagnostics.Endless, Show(target), first.Length < 3
                    ? $"'{Show(target)}' never ends"
                    : $"'{Show(first[0])}' never ends: it uses '{Show(first[1])}', which uses '{Show(first[2])}', and so on");
            }
        }

        /// <summary>If a method doesn't end for any constant, the error is only in the method, and not wherever it's called.</summary>
        private bool IsPlace(Symbol target, Result result) =>
            result.Path.Any(symbol => IsHere(symbol.OriginalDefinition)) || recursion.Follow(target.OriginalDefinition) is { Path.IsEmpty: true };

        private bool IsHere(Symbol definition) => definition.Equals(container.OriginalDefinition)
            || definition is NamedTypeSymbol && container.MethodKind == MethodKind.StaticConstructor && definition.Equals(container.ContainingType);

        private void Report(BoundNode node, DiagnosticDescriptor descriptor, string key, string message)
        {
            if (_reported.Add(key))
            {
                diagnostics.Add(Diagnostic.Create(descriptor, node.Syntax.Location, message));
            }
        }

        private static string Show(Symbol symbol)
        {
            string text = symbol.ToDisplayString(SymbolDisplayFormat.CSharpShortErrorMessageFormat);
            return symbol is MethodSymbol { MethodKind: MethodKind.Constructor } ? "new " + symbol.ContainingType.ToDisplayString(SymbolDisplayFormat.CSharpShortErrorMessageFormat) + "()"
                : symbol is MethodSymbol ? text
                : "the static fields of " + text;
        }
    }

    /// <summary>The calls that a method makes in any case, for given constants.</summary>
    private sealed class CertainCalls(Recursion recursion, Symbol caller) : BoundTreeWalkerWithStackGuard
    {
        private readonly Queue<Symbol> _found = new();

        /// <summary>The constants of the method, or null if it has none yet.</summary>
        private readonly TypeMap? _map = (caller as MethodSymbol)?.TypeSubstitution ?? (caller as NamedTypeSymbol ?? caller.ContainingType).TypeSubstitution;

        /// <summary>Whether the code that follows may not run.</summary>
        private bool _isUncertain;

        /// <summary>Whether the method may have ended.</summary>
        private bool _hasEnded;

        public Queue<Symbol> Find()
        {
            foreach (BoundNode part in recursion.GetCode(caller.OriginalDefinition))
            {
                Visit(part);
            }

            return _found;
        }

        public override BoundNode? Visit(BoundNode? node)
        {
            if (_hasEnded || node is null)
            {
                return null;
            }

            base.Visit(node); // the arguments come before the call
            if (!_isUncertain && !_hasEnded && FindCall(node) is { } target && HasConstants(target.OriginalDefinition))
            {
                _found.Enqueue(Substitute(target));
            }

            return null;
        }

        public override BoundNode? VisitLambda(BoundLambda node) => null;

        public override BoundNode? VisitLocalFunctionStatement(BoundLocalFunctionStatement node) => null;

        public override BoundNode? VisitNameOfOperator(BoundNameOfOperator node) => null;

        public override BoundNode? VisitReturnStatement(BoundReturnStatement node)
        {
            Visit(node.ExpressionOpt);
            return End();
        }

        public override BoundNode? VisitThrowStatement(BoundThrowStatement node)
        {
            Visit(node.ExpressionOpt);
            return End();
        }

        public override BoundNode? VisitThrowExpression(BoundThrowExpression node)
        {
            Visit(node.Expression);
            return End();
        }

        public override BoundNode? VisitGotoStatement(BoundGotoStatement node) => End();

        public override BoundNode? VisitBreakStatement(BoundBreakStatement node) => End();

        public override BoundNode? VisitContinueStatement(BoundContinueStatement node) => End();

        public override BoundNode? VisitAssignmentOperator(BoundAssignmentOperator node)
        {
            // Not the getter of a property that is set.
            switch (node.Left)
            {
                case BoundPropertyAccess property:
                    Visit(property.ReceiverOpt);
                    break;
                case BoundIndexerAccess indexer:
                    Visit(indexer.ReceiverOpt);
                    VisitList(indexer.Arguments);
                    break;
                default:
                    Visit(node.Left);
                    break;
            }

            Visit(node.Right);
            return null;
        }

        public override BoundNode? VisitIfStatement(BoundIfStatement node) => Choose(node.Condition, node.Consequence, node.AlternativeOpt);

        public override BoundNode? VisitConditionalOperator(BoundConditionalOperator node) => Choose(node.Condition, node.Consequence, node.Alternative);

        public override BoundNode? VisitBinaryOperator(BoundBinaryOperator node) => node.OperatorKind.IsLogical()
            ? node.OperatorKind.Operator() == BinaryOperatorKind.Or ? Choose(node.Left, null, node.Right) : Choose(node.Left, node.Right, null)
            : base.VisitBinaryOperator(node);

        public override BoundNode? VisitNullCoalescingOperator(BoundNullCoalescingOperator node)
        {
            Visit(node.LeftOperand);
            Maybe(node.RightOperand);
            return null;
        }

        public override BoundNode? VisitNullCoalescingAssignmentOperator(BoundNullCoalescingAssignmentOperator node)
        {
            Visit(node.LeftOperand);
            Maybe(node.RightOperand);
            return null;
        }

        public override BoundNode? VisitConditionalAccess(BoundConditionalAccess node)
        {
            Visit(node.Receiver);
            Maybe(node.AccessExpression);
            return null;
        }

        public override BoundNode? VisitWhileStatement(BoundWhileStatement node) => Choose(node.Condition, node.Body, null);

        public override BoundNode? VisitForStatement(BoundForStatement node)
        {
            Visit(node.Initializer);
            return node.Condition is null ? Visit(node.Body) : Choose(node.Condition, node.Body, null);
        }

        public override BoundNode? VisitForEachStatement(BoundForEachStatement node)
        {
            Visit(node.Expression);
            Maybe(node.Body);
            return null;
        }

        public override BoundNode? VisitTryStatement(BoundTryStatement node)
        {
            Visit(node.TryBlock);
            bool hadEnded = _hasEnded;
            _hasEnded = false;
            Maybe([.. node.CatchBlocks]);
            _hasEnded |= hadEnded;
            return null;
        }

        public override BoundNode? VisitSwitchStatement(BoundSwitchStatement node)
        {
            Visit(node.Expression);
            object? value = Evaluate(node.Expression);
            BoundSwitchSection? found = null;
            foreach (BoundSwitchSection section in node.SwitchSections)
            {
                foreach (BoundSwitchLabel label in section.SwitchLabels.Where(label => label != node.DefaultLabel))
                {
                    bool? isMatch = value is null || label.WhenClause is not null ? null : IsMatch(label.Pattern, value);
                    if (isMatch is null)
                    {
                        Maybe([.. node.SwitchSections.SelectMany(s => s.Statements)]);
                        return null;
                    }

                    if (isMatch.Value)
                    {
                        found = section;
                        break;
                    }
                }

                if (found is not null)
                {
                    break;
                }
            }

            found ??= node.SwitchSections.FirstOrDefault(section => section.SwitchLabels.Any(label => label == node.DefaultLabel));
            if (found is not null)
            {
                VisitList(found.Statements);
            }

            return null;
        }

        public override BoundNode? VisitConvertedSwitchExpression(BoundConvertedSwitchExpression node)
        {
            VisitSwitch(node);
            return null;
        }

        public override BoundNode? VisitUnconvertedSwitchExpression(BoundUnconvertedSwitchExpression node)
        {
            VisitSwitch(node);
            return null;
        }

        private void VisitSwitch(BoundSwitchExpression node)
        {
            Visit(node.Expression);
            object? value = Evaluate(node.Expression);
            foreach (BoundSwitchExpressionArm arm in node.SwitchArms)
            {
                switch (value is null || arm.WhenClause is not null ? null : IsMatch(arm.Pattern, value))
                {
                    case true:
                        Visit(arm.Value);
                        return;
                    case null:
                        Maybe([.. node.SwitchArms.Select(a => a.Value)]);
                        return;
                }
            }
        }

        private BoundNode? End()
        {
            _hasEnded = true;
            return null;
        }

        private BoundNode? Choose(BoundExpression condition, BoundNode? whenTrue, BoundNode? whenFalse)
        {
            Visit(condition);
            if (Evaluate(condition) is bool value)
            {
                Visit(value ? whenTrue : whenFalse);
            }
            else
            {
                Maybe(whenTrue, whenFalse);
            }

            return null;
        }

        /// <summary>For code that may not run, it only matters whether the method can end there.</summary>
        private void Maybe(params BoundNode?[] nodes)
        {
            bool wasUncertain = _isUncertain, hasEnded = _hasEnded;
            _isUncertain = true;
            foreach (BoundNode? node in nodes)
            {
                _hasEnded = false;
                Visit(node);
                hasEnded |= _hasEnded;
            }

            (_isUncertain, _hasEnded) = (wasUncertain, hasEnded);
        }

        /// <summary>The value of an expression for the constants of this method, or null if they aren't enough.</summary>
        private object? Evaluate(BoundExpression expression)
        {
            switch (expression)
            {
                case { ConstantValueOpt: { IsBad: false, Value: { } known } }:
                    return known;
                case BoundUnaryOperator { OperatorKind: var kind, MethodOpt: null } not when kind.Operator() == UnaryOperatorKind.LogicalNegation:
                    return Evaluate(not.Operand) is bool operand ? !operand : null;
                case BoundBinaryOperator logical when logical.OperatorKind.IsLogical():
                    object? left = Evaluate(logical.Left), right = Evaluate(logical.Right);
                    bool decides = logical.OperatorKind.Operator() == BinaryOperatorKind.Or;
                    return left is bool a && a == decides || right is bool b && b == decides ? decides : left is bool && right is bool ? !decides : null;
                case BoundIsPatternExpression pattern:
                    return Evaluate(pattern.Expression) is { } input && IsMatch(pattern.Pattern, input) is { } isMatch ? isMatch != pattern.IsNegated : null;
            }

            if (Calculations.FromExpression(recursion._library, expression, Patches.FindConstant) is not { } calculation)
            {
                return null;
            }

            TypeSymbol type = Calculations.Write(recursion._library, calculation);
            return Constants.TryDecode(_map is null ? type : _map.SubstituteType(type).Type, out object value, out _) ? value : null;
        }

        private bool? IsMatch(BoundPattern pattern, object value)
        {
            switch (pattern)
            {
                case BoundDiscardPattern:
                    return true;
                case BoundConstantPattern constant:
                    return Compare(Operator.Equal, constant.Value);
                case BoundRelationalPattern relational:
                    return Compare(
                        relational.Relation.Operator() switch
                        {
                            BinaryOperatorKind.LessThan => Operator.Less,
                            BinaryOperatorKind.LessThanOrEqual => Operator.LessOrEqual,
                            BinaryOperatorKind.GreaterThan => Operator.Greater,
                            _ => Operator.GreaterOrEqual,
                        },
                        relational.Value);
                case BoundNegatedPattern negated:
                    return !IsMatch(negated.Negated, value);
                case BoundBinaryPattern binary:
                    bool? left = IsMatch(binary.Left, value), right = IsMatch(binary.Right, value);
                    return binary.Disjunction ? left | right : left & right;
                default:
                    return null;
            }

            bool? Compare(Operator operation, BoundExpression other) =>
                Evaluate(other) is { } constant && Type.GetTypeCode(constant.GetType()) == Type.GetTypeCode(value.GetType()) ? Arithmetic.Calculate(operation, value, constant) as bool? : null;
        }

        private Symbol Substitute(Symbol target)
        {
            if (_map is null)
            {
                return target;
            }

            if (target is NamedTypeSymbol type)
            {
                return _map.SubstituteNamedType(type);
            }

            var method = (MethodSymbol)target;
            return method.OriginalDefinition.AsMember(_map.SubstituteNamedType(method.ContainingType)).ConstructIfGeneric(_map.SubstituteTypes(method.TypeArgumentsWithAnnotations));
        }
    }
}
