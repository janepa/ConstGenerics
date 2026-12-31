using System;
using System.Collections.Generic;
using JetBrains.ReSharper.Psi.CSharp.Impl.Tree;
using JetBrains.ReSharper.Psi.CSharp.Parsing;
using JetBrains.ReSharper.Psi.ExtensionsAPI.Tree;
using JetBrains.ReSharper.Psi.Parsing;
using JetBrains.ReSharper.Psi.TreeBuilder;
using JetBrains.Text;

namespace ConstGenerics.Rider;

// How Rider's tree holds const generics. Its other features only know C#'s own nodes:
//
//   class Buffer<T, int Size>    a type parameter 'Size' that also contains the usage of the type 'int'
//   Buffer<byte, 256>            the usage of a type that has an expression instead of a name
internal static partial class EnginePatches
{
    /// <summary>Whether to accept a constant as a type argument, while the parser only looks ahead in an expression.</summary>
    [ThreadStatic]
    private static bool _acceptConstants;

    /// <summary>Whether <see cref="ParseExpression"/> is parsing a part of a file again.</summary>
    [ThreadStatic]
    private static bool _isParsingAgain;

    /// <summary>Whether the package is installed in the project that the code belongs to.</summary>
    private static bool IsEnabled(CSharpParser parser) => _isParsingAgain || parser.myPreprocessor.myDefinedSymbols.Contains(Names.Symbol);

    private static TokenNodeType? Peek(CSharpParser parser, int tokens) =>
        tokens == 0 ? parser.myLexer.TokenType : LexerUtil.LookaheadToken((ILexer<int>)parser.myLexer, tokens);

    // ---- Declarations: class Buffer<T, int Size>

    /// <summary>Whether a type and a name follow: <c>int Size</c>.</summary>
    private static bool IsAtParameter(CSharpParser parser) =>
        Peek(parser, 0) is { } type && (type == CSharpTokenType.IDENTIFIER || CSharpTokenType.TYPE_KEYWORDS[type]) && Peek(parser, 1) == CSharpTokenType.IDENTIFIER;

    private static bool TypeParameterPrefix(object __instance, ref TreeElement __result) =>
        !ParseParameter(__instance, ElementType.TYPE_PARAMETER_OF_TYPE_DECLARATION, ref __result);

    private static bool MethodParameterPrefix(object __instance, ref TreeElement __result) =>
        !ParseParameter(__instance, ElementType.TYPE_PARAMETER_OF_METHOD_DECLARATION, ref __result);

    private static bool LocalFunctionParameterPrefix(object __instance, ref TreeElement __result) =>
        !ParseParameter(__instance, ElementType.TYPE_PARAMETER_OF_LOCAL_FUNCTION_DECLARATION, ref __result);

    private static bool TypeListPrefix(object __instance, ref TreeElement __result) =>
        !ParseParameterList(__instance, ElementType.TYPE_PARAMETER_OF_TYPE_LIST, p => p.ParseTypeParameterOfTypeDeclaration(), ref __result);

    private static bool MethodListPrefix(object __instance, ref TreeElement __result) =>
        !ParseParameterList(__instance, ElementType.TYPE_PARAMETER_OF_METHOD_LIST, p => p.ParseTypeParameterOfMethodDeclaration(), ref __result);

    private static bool LocalFunctionListPrefix(object __instance, ref TreeElement __result) =>
        !ParseParameterList(__instance, ElementType.TYPE_PARAMETER_OF_LOCAL_FUNCTION_LIST, p => p.ParseTypeParameterOfLocalFunctionDeclaration(), ref __result);

    /// <summary>A list that starts with a type, <c>&lt;int N&gt;</c>: Rider only looks for parameters after an attribute or a name.</summary>
    private static bool ParseParameterList(object instance, CompositeNodeType kind, Func<CSharpParser, TreeElement> parse, ref TreeElement result)
    {
        var parser = (CSharpParser)instance;
        if (!IsEnabled(parser) || Peek(parser, 0) != CSharpTokenType.LT || Peek(parser, 1) is not { } first || !CSharpTokenType.TYPE_KEYWORDS[first] || Peek(parser, 2) != CSharpTokenType.IDENTIFIER)
        {
            return false;
        }

        CompositeElement list = TreeElementFactory.CreateCompositeElement(kind);
        try
        {
            list.AppendNewChild(parser.Match(CSharpTokenType.LT));
            list.AppendNewChild(parse(parser));
            while (Peek(parser, 0) == CSharpTokenType.COMMA)
            {
                list.AppendNewChild(parser.Match(CSharpTokenType.COMMA));
                list.AppendNewChild(parse(parser));
            }

            list.AppendNewChild(parser.MatchGreater());
        }
        catch (SyntaxError error)
        {
            // The declaration goes on after it, with the error in its place.
            if (error.ParsingResult is { } parsed)
            {
                list.AppendNewChild(parsed);
            }

            list.AppendNewChild(TreeElementFactory.CreateErrorElement(error.Message));
        }

        result = list;
        return true;
    }

    private static bool ParseParameter(object instance, CompositeNodeType kind, ref TreeElement result)
    {
        var parser = (CSharpParser)instance;
        if (!IsEnabled(parser))
        {
            return false;
        }

        TreeElement? attributes = null;
        int start = parser.myLexer.CurrentPosition;
        if (Peek(parser, 0) == CSharpTokenType.LBRACKET)
        {
            attributes = parser.ParseAttributeSectionList(); // [Attribute] int Size
        }

        if (!IsAtParameter(parser))
        {
            parser.myLexer.CurrentPosition = start;
            return false;
        }

        CompositeElement parameter = TreeElementFactory.CreateCompositeElement(kind);
        if (attributes is not null)
        {
            parameter.AppendNewChild(attributes);
        }

        parameter.AppendNewChild(parser.ParseTypeUsage());
        parameter.AppendNewChild(parser.ParseIdentifier());
        result = parameter;
        return true;
    }

    /// <summary>
    /// Whether <c>int Add&lt;int N&gt;(…)</c> in a method declares a function there. Rider can't be sure of that in general, and
    /// then looks at what follows. But nothing else has a type and a name between the brackets.
    /// </summary>
    private static bool LocalFunctionPrefix(object __instance, ref CSharpParser.ScanLocalFunctionFlags __result)
    {
        var parser = (CSharpParser)__instance;
        if (!IsEnabled(parser) || Peek(parser, 0) != CSharpTokenType.LT)
        {
            return true;
        }

        for (int at = 1; Peek(parser, at) is { } first; at += 2)
        {
            TokenNodeType? second = Peek(parser, at + 1);
            if (second == CSharpTokenType.IDENTIFIER && (first == CSharpTokenType.IDENTIFIER || CSharpTokenType.TYPE_KEYWORDS[first]))
            {
                __result = (CSharpParser.ScanLocalFunctionFlags)1; // as for an attribute in the list
                return false;
            }

            if (first != CSharpTokenType.IDENTIFIER || second != CSharpTokenType.COMMA)
            {
                break; // not Add<T, …
            }
        }

        return true;
    }

    // ---- Uses: Buffer<byte, 256>

    /// <summary>The list as Rider parses it, but with expressions. Only if there are any, so that all other code stays as it is.</summary>
    private static bool ArgumentListPrefix(object __instance, ref TreeElement __result)
    {
        var parser = (CSharpParser)__instance;
        if (!IsEnabled(parser) || !HasConstants(parser))
        {
            return true;
        }

        CompositeElement list = TreeElementFactory.CreateCompositeElement(ElementType.TYPE_ARGUMENT_LIST);
        try
        {
            list.AppendNewChild(parser.Match(CSharpTokenType.LT));
            while (true)
            {
                if (IsAtConstant(parser, 0))
                {
                    CompositeElement argument = TreeElementFactory.CreateCompositeElement(ElementType.USER_TYPE_USAGE);
                    argument.AppendNewChild(ParseConstant(parser, 0));
                    list.AppendNewChild(argument);
                }
                else if (!IsEnd(Peek(parser, 0)))
                {
                    list.AppendNewChild(parser.ParseTypeUsage());
                }

                if (Peek(parser, 0) != CSharpTokenType.COMMA)
                {
                    break;
                }

                list.AppendNewChild(parser.Match(CSharpTokenType.COMMA));
            }

            list.AppendNewChild(parser.MatchGreater());
        }
        catch (SyntaxError error)
        {
            if (error.ParsingResult is { } parsed)
            {
                list.AppendNewChild(parsed);
            }

            error.ParsingResult = list;
            parser.HandleErrorInTypeArgumentList(list, error);
        }

        __result = list;
        return false;
    }

    /// <summary>Whether one of the arguments in the list that starts here is a constant. Not those in lists inside of it.</summary>
    private static bool HasConstants(CSharpParser parser)
    {
        const int limit = 1000; // of a list without an end
        int depth = 0;
        for (int at = 1; at < limit; at++)
        {
            if (depth == 0 && Peek(parser, at - 1) is var before && (before == CSharpTokenType.COMMA || at == 1) && IsAtConstant(parser, at))
            {
                return true;
            }

            TokenNodeType? token = Peek(parser, at);
            if (token is null || token == CSharpTokenType.SEMICOLON || token == CSharpTokenType.LBRACE)
            {
                return false;
            }

            depth += token == CSharpTokenType.LT ? 1 : token == CSharpTokenType.GT ? -1 : Nesting(token);
            if (depth < 0)
            {
                return false;
            }
        }

        return false;
    }

    /// <summary>In an expression, <c>a &lt; 4</c> with a space is a comparison, and <c>A&lt;4</c> can be the start of type arguments.</summary>
    private static void ScanArgumentsPrefix(object __instance, out bool __state)
    {
        __state = _acceptConstants;
        var parser = (CSharpParser)__instance;
        _acceptConstants = IsEnabled(parser) && parser.myLexer.TokenStart is > 0 and var start && !char.IsWhiteSpace(parser.myLexer.Buffer[start - 1]);
    }

    private static void ScanArgumentsFinalizer(bool __state) => _acceptConstants = __state;

    /// <summary><c>$"{row is Row&lt;5&gt;}"</c>: Rider only knows the <c>}</c> outside of strings as an end of type arguments.</summary>
    private static void ScanKindPostfix(object __instance, ref CSharpParser.ScanTypeArgumentListKind __result)
    {
        var parser = (CSharpParser)__instance;
        if (__result == CSharpParser.ScanTypeArgumentListKind.PossibleTypeArgumentList && IsEnabled(parser) && Peek(parser, 0) is { } next && InterpolationEnds.Contains(next))
        {
            __result = CSharpParser.ScanTypeArgumentListKind.DefiniteTypeArgumentList;
        }
    }

    private static bool ScanTypePrefix(object __instance, ref TokenNodeType? lastTokenType, ref CSharpParser.ScanTypeFlags __result)
    {
        var parser = (CSharpParser)__instance;
        if (!_acceptConstants || !IsAtConstant(parser, 0))
        {
            return true;
        }

        for (int depth = 0; Peek(parser, 0) is { } token && (depth > 0 || !IsEnd(token)); parser.myLexer.Advance())
        {
            depth += Nesting(token);
            if (depth < 0 || token == CSharpTokenType.SEMICOLON || (depth == 0 && NeedsParentheses(token)))
            {
                break; // a < Max - 1 && b > (2)
            }

            if (depth == 0 && token == CSharpTokenType.LT && SkipArguments(parser, 0) is > 0 and var end)
            {
                for (int i = 1; i < end; i++)
                {
                    parser.myLexer.Advance(); // to the end of A<5>.Max
                }
            }

            lastTokenType = token;
        }

        __result = CSharpParser.ScanTypeFlags.NonGenericTypeOrExpression;
        return false;
    }

    /// <summary>1 for a token that starts something in which a comma or a &gt; isn't the end of an argument, and -1 for its end.</summary>
    private static int Nesting(TokenNodeType token) =>
        token == CSharpTokenType.LPARENTH || token == CSharpTokenType.LBRACKET || InterpolatedStarts.Contains(token) ? 1
        : token == CSharpTokenType.RPARENTH || token == CSharpTokenType.RBRACKET || InterpolatedEnds.Contains(token) ? -1
        : 0;

    private static bool IsEnd(TokenNodeType? token) => token == CSharpTokenType.COMMA || token == CSharpTokenType.GT;

    private static bool IsLiteral(TokenNodeType? token) => token is not null && Literals.Contains(token);

    private static readonly HashSet<TokenNodeType> Literals =
    [
        CSharpTokenType.INTEGER_LITERAL, CSharpTokenType.FLOAT_LITERAL, CSharpTokenType.CHARACTER_LITERAL,
        CSharpTokenType.STRING_LITERAL_REGULAR, CSharpTokenType.STRING_LITERAL_VERBATIM,
        CSharpTokenType.SINGLE_LINE_RAW_STRING_LITERAL, CSharpTokenType.MULTI_LINE_RAW_STRING_LITERAL,
        CSharpTokenType.TRUE_KEYWORD, CSharpTokenType.FALSE_KEYWORD, CSharpTokenType.NULL_KEYWORD, CSharpTokenType.DEFAULT_KEYWORD,
    ];

    /// <summary>The first part of <c>$"a{Name}b"</c>, up to the brace.</summary>
    private static readonly HashSet<TokenNodeType> InterpolatedStarts =
    [
        CSharpTokenType.INTERPOLATED_STRING_REGULAR_START, CSharpTokenType.INTERPOLATED_STRING_VERBATIM_START,
        CSharpTokenType.INTERPOLATED_STRING_RAW_SINGLE_LINE_START, CSharpTokenType.INTERPOLATED_STRING_RAW_MULTI_LINE_START,
    ];

    /// <summary>What can follow the <c>Name</c> of <c>$"a{Name}b"</c>.</summary>
    private static readonly HashSet<TokenNodeType> InterpolationEnds =
    [
        CSharpTokenType.INTERPOLATED_STRING_REGULAR_MIDDLE, CSharpTokenType.INTERPOLATED_STRING_REGULAR_END, CSharpTokenType.INTERPOLATED_FORMAT_SPECIFIER_REGULAR,
        CSharpTokenType.INTERPOLATED_STRING_VERBATIM_MIDDLE, CSharpTokenType.INTERPOLATED_STRING_VERBATIM_END, CSharpTokenType.INTERPOLATED_FORMAT_SPECIFIER_VERBATIM,
        CSharpTokenType.INTERPOLATED_STRING_RAW_INSERT_END, CSharpTokenType.INTERPOLATED_FORMAT_SPECIFIER_RAW,
    ];

    private static readonly HashSet<TokenNodeType> InterpolatedEnds =
    [
        CSharpTokenType.INTERPOLATED_STRING_REGULAR_END, CSharpTokenType.INTERPOLATED_STRING_VERBATIM_END, CSharpTokenType.INTERPOLATED_STRING_RAW_END,
    ];

    /// <summary>
    /// Whether an expression follows that can't be a type, as the compiler extension decides it (<c>IsAtLiteral</c> and
    /// <c>IsAtExpression</c>). A name can be both: <see cref="NamePostfix"/> decides about names.
    /// </summary>
    private static bool IsAtConstant(CSharpParser parser, int at)
    {
        TokenNodeType? first = Peek(parser, at), second = Peek(parser, at + 1);
        if (IsLiteral(first))
        {
            return IsEnd(second) || IsOperator(second) || second == CSharpTokenType.ASTERISK || (first == CSharpTokenType.DEFAULT_KEYWORD && second == CSharpTokenType.LPARENTH);
        }

        if (first == CSharpTokenType.MINUS || first == CSharpTokenType.PLUS || first == CSharpTokenType.TILDE || first == CSharpTokenType.EXCL
            || first == CSharpTokenType.SIZEOF_KEYWORD || first == CSharpTokenType.CHECKED_KEYWORD || first == CSharpTokenType.UNCHECKED_KEYWORD
            || first == CSharpTokenType.INTERPOLATED_STRING_REGULAR || first == CSharpTokenType.INTERPOLATED_STRING_VERBATIM
            || (first is not null && InterpolatedStarts.Contains(first)))
        {
            return true;
        }

        if (first == CSharpTokenType.LPARENTH)
        {
            // (1 + 2), (Max > 1 ? 2 : 3), or a cast: (byte)5. But (int, string) is a type.
            return IsLiteral(second)
                || IsAtConstant(parser, at + 1)
                || (second == CSharpTokenType.IDENTIFIER && IsOperatorInParentheses(Peek(parser, SkipName(parser, at + 1))))
                || (second is not null && CSharpTokenType.TYPE_KEYWORDS[second] && Peek(parser, at + 2) == CSharpTokenType.RPARENTH
                    ? !IsEnd(Peek(parser, at + 3))
                    : !IsTuple(parser, at));
        }

        if (first is not null && CSharpTokenType.TYPE_KEYWORDS[first])
        {
            return second == CSharpTokenType.DOT; // int.MaxValue
        }

        if (first != CSharpTokenType.IDENTIFIER)
        {
            return false;
        }

        // Max * 2 is an expression, and Point*, Point** and Point*[] are types. nameof(Max) is the only method.
        int next = SkipName(parser, at);
        return second == CSharpTokenType.LPARENTH
            || IsOperator(Peek(parser, next))
            || (Peek(parser, next) == CSharpTokenType.ASTERISK && Peek(parser, next + 1) is { } factor && !IsEnd(factor)
                && factor != CSharpTokenType.ASTERISK && factor != CSharpTokenType.LBRACKET && factor != CSharpTokenType.RPARENTH && factor != CSharpTokenType.QUEST);
    }

    private static bool IsOperator(TokenNodeType? token) =>
        token == CSharpTokenType.PLUS || token == CSharpTokenType.MINUS || token == CSharpTokenType.DIV || token == CSharpTokenType.PERC || token == CSharpTokenType.LTLT
        || token == CSharpTokenType.OR || token == CSharpTokenType.AND || token == CSharpTokenType.XOR;

    /// <summary>The operators that <see cref="ParseConstant"/> leaves alone.</summary>
    private static bool NeedsParentheses(TokenNodeType token) =>
        token == CSharpTokenType.ANDAND || token == CSharpTokenType.OROR || token == CSharpTokenType.EQEQ || token == CSharpTokenType.NE || token == CSharpTokenType.LE
        || token == CSharpTokenType.GE || token == CSharpTokenType.QUEST || token == CSharpTokenType.EQ || token == CSharpTokenType.LAMBDA_ARROW
        || token == CSharpTokenType.IS_KEYWORD || token == CSharpTokenType.AS_KEYWORD;

    /// <summary>What can follow a name in parentheses, if that is not the start of a tuple type.</summary>
    private static bool IsOperatorInParentheses(TokenNodeType? token) =>
        token == CSharpTokenType.RPARENTH || token == CSharpTokenType.GT || token == CSharpTokenType.GE || token == CSharpTokenType.LE
        || token == CSharpTokenType.EQEQ || token == CSharpTokenType.NE || token == CSharpTokenType.ANDAND || token == CSharpTokenType.OROR;

    /// <summary>The place after a name such as <c>Limits.Max</c>, <c>global::Limits.Max</c> or <c>Buffer&lt;byte, 5&gt;.Max</c>.</summary>
    private static int SkipName(CSharpParser parser, int at)
    {
        at++;
        while (true)
        {
            int dot = Peek(parser, at) == CSharpTokenType.LT ? SkipArguments(parser, at) : at;
            if ((Peek(parser, dot) != CSharpTokenType.DOT && Peek(parser, dot) != CSharpTokenType.DOUBLE_COLON) || Peek(parser, dot + 1) != CSharpTokenType.IDENTIFIER)
            {
                return at;
            }

            at = dot + 2;
        }
    }

    /// <summary>The place after the type arguments that start here, or the same place if they have no end.</summary>
    private static int SkipArguments(CSharpParser parser, int start)
    {
        int depth = 0;
        for (int at = start; Peek(parser, at) is { } token && !IsEndOfCode(token); at++)
        {
            depth += token == CSharpTokenType.LT ? 1 : token == CSharpTokenType.GT ? -1 : 0;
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
    private static bool IsTuple(CSharpParser parser, int start)
    {
        int depth = 0;
        for (int at = start; Peek(parser, at) is { } token && !IsEndOfCode(token); at++)
        {
            int nesting = Nesting(token);
            depth += nesting;
            if (nesting < 0 && depth == 0)
            {
                return at == start + 1; // ()
            }

            if (token == CSharpTokenType.COMMA && depth == 1)
            {
                return true;
            }
        }

        return true;
    }

    private static bool IsEndOfCode(TokenNodeType token) => token == CSharpTokenType.SEMICOLON || token == CSharpTokenType.LBRACE || token == CSharpTokenType.RBRACE;

    /// <summary>
    /// Parses an expression up to the next <c>,</c> or <c>&gt;</c>. As in C++, an expression with <c>&gt;</c> in it needs parentheses.
    /// So the operators below <c>+</c> can't be left to Rider's own parser, which would read on after the <c>&gt;</c>.
    /// </summary>
    private static TreeElement ParseConstant(CSharpParser parser, int level)
    {
        (TokenNodeType Token, CompositeNodeType Expression)[] operators =
        [
            (CSharpTokenType.OR, ElementType.BITWISE_INCLUSIVE_OR_EXPRESSION),
            (CSharpTokenType.XOR, ElementType.BITWISE_EXCLUSIVE_OR_EXPRESSION),
            (CSharpTokenType.AND, ElementType.BITWISE_AND_EXPRESSION),
            (CSharpTokenType.LTLT, ElementType.SHIFT_EXPRESSION),
        ];
        if (level == operators.Length)
        {
            return parser.ParseExpressionAdd();
        }

        TreeElement left = ParseConstant(parser, level + 1);
        while (Peek(parser, 0) == operators[level].Token)
        {
            CompositeElement expression = TreeElementFactory.CreateCompositeElement(operators[level].Expression);
            expression.AppendNewChild(left);
            expression.AppendNewChild(parser.Match(operators[level].Token));
            expression.AppendNewChild(ParseConstant(parser, level + 1));
            left = expression;
        }

        return left;
    }
}
