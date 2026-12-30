using System.Collections.Generic;
using System.Collections.Immutable;
using System.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Completion;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Tags;
using Microsoft.CodeAnalysis.Text;

namespace ConstGenerics;

/// <summary>
/// Completes the names of constants between the <c>&lt;&gt;</c>, where C# itself only offers types:
/// <c>Buffer&lt;byte, Limits.Max&gt;</c>.
/// </summary>
/// <remarks>Also extends the compiler in Visual Studio's own process: see <see cref="RefactoringActivator"/>.</remarks>
[ExportCompletionProvider(Names.Namespace, LanguageNames.CSharp)]
[Shared]
public sealed class ConstantCompletion : CompletionProvider
{
    private const string Description = "Description";

    public ConstantCompletion() => HostWorkspaces.Watch();

    public override bool ShouldTriggerCompletion(SourceText text, int caretPosition, CompletionTrigger trigger, Microsoft.CodeAnalysis.Options.OptionSet options) =>
        trigger.Kind == CompletionTriggerKind.Insertion && caretPosition > 0 && text[caretPosition - 1] is '<' or '.' or ',' or ' ';

    public override async Task ProvideCompletionsAsync(CompletionContext context)
    {
        HostWorkspaces.Add(context.Document.Project.Solution.Workspace);
        if (context.Document.Project.ParseOptions?.PreprocessorSymbolNames.Contains(Names.Symbol) != true
            || await context.Document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false) is not { } root)
        {
            return;
        }

        SyntaxToken before = root.FindToken(context.CompletionListSpan.Start);
        if (before.SpanStart >= context.CompletionListSpan.Start)
        {
            before = before.GetPreviousToken();
        }

        ExpressionSyntax? container = null;
        if (before.IsKind(SyntaxKind.DotToken))
        {
            container = FindContainer(before);
            before = container?.GetFirstToken().GetPreviousToken() ?? default;
        }

        if (!IsInTypeArguments(before) || await context.Document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false) is not { } model)
        {
            return;
        }

        foreach (ISymbol constant in FindConstants(model, context.CompletionListSpan.Start, container, context.CancellationToken))
        {
            context.AddItem(CompletionItem.Create(
                constant.Name,
                properties: ImmutableDictionary<string, string>.Empty.Add(Description, constant.ToDisplayString()),
                tags: [constant is IFieldSymbol { ContainingType.TypeKind: TypeKind.Enum } ? WellKnownTags.EnumMember : WellKnownTags.Constant]));
        }
    }

    public override Task<CompletionDescription?> GetDescriptionAsync(Document document, CompletionItem item, CancellationToken cancellationToken) =>
        Task.FromResult<CompletionDescription?>(CompletionDescription.FromText(item.Properties.TryGetValue(Description, out string? text) ? $"const {text}" : ""));

    /// <summary>The <c>A.B</c> before the dot of <c>A.B.</c>.</summary>
    private static ExpressionSyntax? FindContainer(SyntaxToken dot) => dot.Parent switch
    {
        QualifiedNameSyntax name when name.DotToken == dot => name.Left,
        MemberAccessExpressionSyntax access when access.OperatorToken == dot => access.Expression,
        _ => null,
    };

    /// <summary>
    /// Whether the <c>&lt;</c> or <c>,</c> before a word is that of type arguments. While they are typed, the <c>&gt;</c> is
    /// missing, so C# may have read a comparison: <c>new Buffer&lt;byte, Limits.</c>. A type on its left shows that it isn't one.
    /// </summary>
    private static bool IsInTypeArguments(SyntaxToken token)
    {
        if (token.Parent is TypeArgumentListSyntax)
        {
            return true;
        }

        int depth = 0;
        for (int i = 0; i < 100; i++, token = token.GetPreviousToken())
        {
            switch (token.Kind())
            {
                case SyntaxKind.GreaterThanToken:
                    depth++;
                    break;
                case SyntaxKind.LessThanToken when depth > 0:
                    depth--;
                    break;
                case SyntaxKind.LessThanToken:
                    SyntaxToken name = token.GetPreviousToken();
                    return name.IsKind(SyntaxKind.IdentifierToken) && name.Span.End == token.SpanStart;
                case SyntaxKind.IdentifierToken or SyntaxKind.DotToken or SyntaxKind.CommaToken or SyntaxKind.QuestionToken:
                case SyntaxKind.NumericLiteralToken or SyntaxKind.StringLiteralToken or SyntaxKind.CharacterLiteralToken or SyntaxKind.NullKeyword or SyntaxKind.TrueKeyword or SyntaxKind.FalseKeyword:
                case var kind when SyntaxFacts.IsPredefinedType(kind):
                    break;
                default:
                    return false;
            }
        }

        return false;
    }

    private static IEnumerable<ISymbol> FindConstants(SemanticModel model, int position, ExpressionSyntax? container, CancellationToken cancellationToken)
    {
        if (container is null)
        {
            return model.LookupSymbols(position).Where(symbol => symbol is IFieldSymbol { IsConst: true } || symbol is ILocalSymbol { IsConst: true } local && local.Locations.All(l => l.SourceSpan.End < position));
        }

        ISymbol? type = model.GetSymbolInfo(container, cancellationToken).Symbol
            ?? model.GetSpeculativeSymbolInfo(position, container, SpeculativeBindingOption.BindAsTypeOrNamespace).Symbol;
        return type is INamedTypeSymbol named
            ? model.LookupSymbols(position, named).Where(symbol => symbol is IFieldSymbol { IsConst: true })
            : [];
    }
}
