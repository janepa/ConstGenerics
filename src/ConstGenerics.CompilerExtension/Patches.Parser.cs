using System;
using System.Linq;
using System.Runtime.CompilerServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax.InternalSyntax;
using SyntaxFactory = Microsoft.CodeAnalysis.CSharp.Syntax.InternalSyntax.SyntaxFactory;
using SyntaxToken = Microsoft.CodeAnalysis.CSharp.Syntax.InternalSyntax.SyntaxToken;

namespace ConstGenerics;

// How the syntax tree holds const generics. Other code, such as editors and analyzers, only knows C#'s own nodes:
//
//   class Buffer<T, int Size>    a type parameter 'Size' with the "variance keyword" 'int'
//   Buffer<byte, 256>            an identifier name, whose identifier is the token '256'
//   Buffer<byte, 2 * Max>        an array type without an element type, whose size is the expression
internal static partial class Patches
{
    private static readonly ConditionalWeakTable<ParseOptions, object> Enabled = new();

    /// <summary>Whether to accept a constant as a type argument, while the parser only looks ahead in an expression.</summary>
    [ThreadStatic]
    private static bool s_acceptConstants;

    /// <summary>Whether the package is installed in the project that the code belongs to.</summary>
    private static bool IsEnabled(ParseOptions options) => (bool)Enabled.GetValue(options, static o => o.PreprocessorSymbolNames.Contains(Names.Symbol));

    private static bool IsEnabled(LanguageParser parser) => IsEnabled(parser.Options) || LoadingProjects.IsParsingAgain;

    private static bool IsLiteral(SyntaxKind kind) =>
        kind is SyntaxKind.NumericLiteralToken or SyntaxKind.StringLiteralToken or SyntaxKind.CharacterLiteralToken
            or SyntaxKind.TrueKeyword or SyntaxKind.FalseKeyword or SyntaxKind.NullKeyword or SyntaxKind.DefaultKeyword;

    // ---- Files

    private static void BeforeFile(out bool __state) => __state = StaleFiles.IsWatching;

    private static void AfterFile(LanguageParser __instance, ref CompilationUnitSyntax __result, bool __state)
    {
        // A file is only fresh if the patches were complete when the parser started with it.
        if (__state)
        {
            LoadingProjects.ParseAgain(__instance, ref __result);
            StaleFiles.AddFresh(__result);
        }
    }

    // ---- Declarations: class Buffer<T, int Size>

    /// <summary>Whether a type and a name follow: <c>int Size</c>.</summary>
    private static bool IsAtParameter(LanguageParser parser) =>
        IsEnabled(parser)
        && (SyntaxFacts.IsPredefinedType(Peek(parser, 0)) || Peek(parser, 0) == SyntaxKind.IdentifierToken)
        && Peek(parser, 1) == SyntaxKind.IdentifierToken;

    private static void IsStartOfParameter(LanguageParser __instance, ref bool __result) => __result |= IsAtParameter(__instance);

    private static bool ParseParameter(LanguageParser __instance, ref TypeParameterSyntax __result)
    {
        if (!IsEnabled(__instance))
        {
            return true;
        }

        GreenNode? attributes = null;
        if (Peek(__instance, 0) == SyntaxKind.OpenBracketToken)
        {
            // [Attribute] int Size
            LanguageParser.ResetPoint start = __instance.GetResetPoint();
            attributes = __instance.ParseAttributeDeclarations(inExpressionContext: false).Node;
            if (!IsAtParameter(__instance))
            {
                __instance.Reset(ref start);
                __instance.Release(ref start);
                return true;
            }

            __instance.Release(ref start);
        }
        else if (!IsAtParameter(__instance))
        {
            return true;
        }

        SyntaxToken type = __instance.EatToken();
        __result = new TypeParameterSyntax(SyntaxKind.TypeParameter, attributes, type, __instance.EatToken());
        return false;
    }

    // ---- Uses: Buffer<byte, 256>

    private static bool ParseArgument(LanguageParser __instance, ref TypeSyntax __result)
    {
        if (!IsEnabled(__instance))
        {
            return true;
        }

        if (IsAtLiteral(__instance))
        {
            __result = new IdentifierNameSyntax(SyntaxKind.IdentifierName, __instance.EatToken());
            return false;
        }

        if (!IsAtExpression(__instance))
        {
            return true;
        }

        __result = new ArrayTypeSyntax(
            SyntaxKind.ArrayType,
            new IdentifierNameSyntax(SyntaxKind.IdentifierName, SyntaxFactory.MissingToken(SyntaxKind.IdentifierToken)),
            new ArrayRankSpecifierSyntax(
                SyntaxKind.ArrayRankSpecifier,
                SyntaxFactory.MissingToken(SyntaxKind.OpenBracketToken),
                ParseConstantExpression(__instance),
                SyntaxFactory.MissingToken(SyntaxKind.CloseBracketToken)));
        return false;
    }

    /// <summary>In an expression, <c>a &lt; 4</c> with a space is a comparison, and <c>A&lt;4</c> can be the start of type arguments.</summary>
    private static void BeforeScanningArguments(LanguageParser __instance, out bool __state)
    {
        __state = s_acceptConstants;
        s_acceptConstants = IsEnabled(__instance) && !IsAfterSpace(__instance);
    }

    private static void AfterScanningArguments(bool __state) => s_acceptConstants = __state;

    private static bool ScanArgument(LanguageParser __instance, ref SyntaxToken? lastTokenOfType, ref LanguageParser.ScanTypeFlags __result)
    {
        if (!s_acceptConstants)
        {
            return true;
        }

        if (IsAtLiteral(__instance))
        {
            lastTokenOfType = __instance.EatToken();
        }
        else if (IsAtExpression(__instance))
        {
            // An expression can have types in it, and there C# has to scan for those only.
            lastTokenOfType = __instance.CurrentToken;
            s_acceptConstants = false;
            try
            {
                ParseConstantExpression(__instance);
            }
            finally
            {
                s_acceptConstants = true;
            }
        }
        else
        {
            return true;
        }

        __result = LanguageParser.ScanTypeFlags.NonGenericTypeOrExpression;
        return false;
    }

    /// <remarks>The parser has a field for this, <c>_prevTokenTrailingTrivia</c>, but it can be wrong when only a change is parsed.</remarks>
    private static bool IsAfterSpace(LanguageParser parser)
    {
        int previous = parser._tokenOffset - 1;
        GreenNode? before = previous < 0 ? null
            : parser._blendedTokens is { } blended ? blended[previous].Token ?? blended[previous].Node?.Green // a part of the file that didn't change
            : parser._lexedTokens[previous].Value;
        return before is null ? parser._prevTokenTrailingTrivia is { FullWidth: > 0 } : before.GetTrailingTriviaWidth() > 0;
    }

    private static SyntaxKind Peek(LanguageParser parser, int tokens) => tokens == 0 ? parser.CurrentToken.Kind : parser.PeekToken(tokens).Kind;

    private static bool IsEnd(SyntaxKind kind) => kind is SyntaxKind.CommaToken or SyntaxKind.GreaterThanToken;

    private static bool IsAtLiteral(LanguageParser parser) => IsLiteral(Peek(parser, 0)) && IsEnd(Peek(parser, 1));

    /// <summary>Whether an expression follows that can't be a type. A name can be both, so <see cref="BindConstant"/> decides about names.</summary>
    private static bool IsAtExpression(LanguageParser parser, int at = 0)
    {
        SyntaxKind first = Peek(parser, at), second = Peek(parser, at + 1);
        if (first is SyntaxKind.SingleLineRawStringLiteralToken or SyntaxKind.MultiLineRawStringLiteralToken)
        {
            return true;
        }

        if (IsLiteral(first))
        {
            return IsOperator(second) || second == SyntaxKind.AsteriskToken || (first == SyntaxKind.DefaultKeyword && second == SyntaxKind.OpenParenToken);
        }

        if (first is SyntaxKind.MinusToken or SyntaxKind.PlusToken or SyntaxKind.TildeToken or SyntaxKind.ExclamationToken or SyntaxKind.SizeOfKeyword
            or SyntaxKind.CheckedKeyword or SyntaxKind.UncheckedKeyword or SyntaxKind.InterpolatedStringToken)
        {
            return true;
        }

        if (first == SyntaxKind.OpenParenToken)
        {
            // (1 + 2), (Max > 1 ? 2 : 3), or a cast: (byte)5. But (int, string) is a type.
            return IsLiteral(second)
                || IsAtExpression(parser, at + 1)
                || (second == SyntaxKind.IdentifierToken && IsOperatorInParentheses(Peek(parser, SkipName(parser, at + 1))))
                || (SyntaxFacts.IsPredefinedType(second) && Peek(parser, at + 2) == SyntaxKind.CloseParenToken
                    ? !IsEnd(Peek(parser, at + 3))
                    : !IsTuple(parser, at));
        }

        if (SyntaxFacts.IsPredefinedType(first))
        {
            return second == SyntaxKind.DotToken; // int.MaxValue
        }

        if (first != SyntaxKind.IdentifierToken)
        {
            return false;
        }

        if (second == SyntaxKind.OpenParenToken && parser.PeekToken(at).ValueText == "nameof")
        {
            return true;
        }

        int next = SkipName(parser, at);

        // Max * 2 is an expression, and Point*, Point** and Point*[] are types
        return IsOperator(Peek(parser, next))
            || (Peek(parser, next) == SyntaxKind.AsteriskToken && !IsEnd(Peek(parser, next + 1)) && Peek(parser, next + 1)
                is not (SyntaxKind.AsteriskToken or SyntaxKind.OpenBracketToken or SyntaxKind.CloseParenToken or SyntaxKind.QuestionToken or SyntaxKind.EndOfFileToken));

        static bool IsOperator(SyntaxKind kind) =>
            kind is SyntaxKind.PlusToken or SyntaxKind.MinusToken or SyntaxKind.SlashToken or SyntaxKind.PercentToken or SyntaxKind.LessThanLessThanToken
                or SyntaxKind.BarToken or SyntaxKind.AmpersandToken or SyntaxKind.CaretToken;
    }

    /// <summary>The place after a name such as <c>Limits.Max</c>, <c>global::Limits.Max</c> or <c>Buffer&lt;byte, 5&gt;.Max</c>.</summary>
    private static int SkipName(LanguageParser parser, int at)
    {
        at++;
        while (true)
        {
            int dot = Peek(parser, at) == SyntaxKind.LessThanToken ? SkipArguments(parser, at) : at;
            if (Peek(parser, dot) is not (SyntaxKind.DotToken or SyntaxKind.ColonColonToken) || Peek(parser, dot + 1) != SyntaxKind.IdentifierToken)
            {
                return at;
            }

            at = dot + 2;
        }
    }

    /// <summary>The place after the type arguments that start here, or the same place if they have no end.</summary>
    private static int SkipArguments(LanguageParser parser, int start)
    {
        int depth = 0;
        for (int at = start; !IsEndOfCode(Peek(parser, at)); at++)
        {
            depth += Peek(parser, at) switch { SyntaxKind.LessThanToken => 1, SyntaxKind.GreaterThanToken => -1, _ => 0 };
            if (depth == 0)
            {
                return at + 1;
            }
        }

        return start;
    }

    /// <summary>
    /// Whether what is in the parentheses here may be a tuple type. That has a comma: <c>(int, string)</c>. But <c>(Fast ? 1 : 2)</c>
    /// hasn't. If the code ends before the parentheses do, it may be anything.
    /// </summary>
    private static bool IsTuple(LanguageParser parser, int start)
    {
        int depth = 0;
        for (int at = start; !IsEndOfCode(Peek(parser, at)); at++)
        {
            switch (Peek(parser, at))
            {
                case SyntaxKind.OpenParenToken or SyntaxKind.OpenBracketToken:
                    depth++;
                    break;
                case SyntaxKind.CloseParenToken or SyntaxKind.CloseBracketToken:
                    if (--depth == 0)
                    {
                        return at == start + 1; // ()
                    }

                    break;
                case SyntaxKind.CommaToken when depth == 1:
                    return true;
            }
        }

        return true;
    }

    private static bool IsEndOfCode(SyntaxKind kind) => kind is SyntaxKind.EndOfFileToken or SyntaxKind.SemicolonToken or SyntaxKind.OpenBraceToken or SyntaxKind.CloseBraceToken;

    /// <summary>What can follow a name in parentheses, if that is not the start of a tuple type.</summary>
    private static bool IsOperatorInParentheses(SyntaxKind kind) =>
        kind is SyntaxKind.CloseParenToken or SyntaxKind.GreaterThanToken or SyntaxKind.GreaterThanEqualsToken or SyntaxKind.LessThanEqualsToken
            or SyntaxKind.EqualsEqualsToken or SyntaxKind.ExclamationEqualsToken or SyntaxKind.AmpersandAmpersandToken or SyntaxKind.BarBarToken;

    /// <summary>
    /// Parses an expression up to the next <c>,</c> or <c>&gt;</c>. As in C++, an expression with <c>&gt;</c> in it needs parentheses.
    /// So the operators below <c>+</c> can't be left to C#'s own parser, which would read on after the <c>&gt;</c>.
    /// </summary>
    private static ExpressionSyntax ParseConstantExpression(LanguageParser parser, int level = 0)
    {
        (SyntaxKind Token, SyntaxKind Expression)[] operators =
        [
            (SyntaxKind.BarToken, SyntaxKind.BitwiseOrExpression),
            (SyntaxKind.CaretToken, SyntaxKind.ExclusiveOrExpression),
            (SyntaxKind.AmpersandToken, SyntaxKind.BitwiseAndExpression),
            (SyntaxKind.LessThanLessThanToken, SyntaxKind.LeftShiftExpression),
        ];
        if (level == operators.Length)
        {
            return parser.ParseSubExpression(LanguageParser.Precedence.Shift);
        }

        ExpressionSyntax left = ParseConstantExpression(parser, level + 1);
        while (Peek(parser, 0) == operators[level].Token)
        {
            SyntaxToken token = parser.EatToken();
            left = SyntaxFactory.BinaryExpression(operators[level].Expression, left, token, ParseConstantExpression(parser, level + 1));
        }

        return left;
    }
}
