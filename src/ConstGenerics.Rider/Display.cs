using System;
using System.Collections.Generic;
using System.Net;
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Psi.CSharp;
using JetBrains.ReSharper.Psi.Resolve;
using JetBrains.UI.RichText;
using JetBrains.Util;

namespace ConstGenerics.Rider;

internal static partial class EnginePatches
{
    /// <summary>Shows <c>Buffer&lt;byte, 256&gt;</c> as it is written, and not the type that stands for <c>256</c>.</summary>
    private static bool PresentPrefix(IDeclaredType declaredType, RichText builder) => !Append(declaredType, builder, static text => text);

    /// <summary>The same in tooltips, which are HTML.</summary>
    private static bool PresentHtmlPrefix(IDeclaredType declaredType, RichText builder) => !Append(declaredType, builder, WebUtility.HtmlEncode);

    private static bool Append(IDeclaredType type, RichText builder, Func<string, string?> encode)
    {
        try
        {
            if (ConstantText.Of(type) is { } text)
            {
                builder.Append(encode(text));
                return true;
            }
        }
        catch (Exception e) when (IsSwallowed(e))
        {
        }

        return false;
    }

    /// <summary>Shows a declaration as <c>Buffer&lt;T, int Size&gt;</c>, and not as <c>Buffer&lt;T, Size&gt;</c>.</summary>
    /// <param name="typeParameterRanges">Where each parameter is, counted from <paramref name="currentLength"/> before the text.</param>
    private static void TypeParametersPostfix(
        DeclaredElementPresenterStyle presenter, IList<ITypeParameter> typeParameters, ISubstitution substitution, int currentLength, ref TextRange[]? typeParameterRanges, ref RichText __result)
    {
        try
        {
            if (typeParameterRanges is null || !substitution.IsIdOrEmpty())
            {
                return;
            }

            for (int i = typeParameters.Count - 1; i >= 0; i--)
            {
                if (FindType(typeParameters[i]) is not { } type)
                {
                    continue;
                }

                RichText shown = type.GetPresentableName(CSharpLanguage.Instance!, presenter.TypePresentationStyle).Append(" ");
                TextRange range = typeParameterRanges[i];
                __result = __result.Insert(range.StartOffset - currentLength, shown);
                typeParameterRanges[i] = new TextRange(range.StartOffset, range.EndOffset + shown.Length);
                for (int j = i + 1; j < typeParameterRanges.Length; j++)
                {
                    typeParameterRanges[j] = typeParameterRanges[j].Shift(shown.Length);
                }
            }
        }
        catch (Exception e) when (IsSwallowed(e))
        {
        }
    }

    /// <summary>Leaves out <c>where Size : struct, IConst&lt;int&gt;</c>, which nobody has written.</summary>
    private static void HasConstraintsPostfix(ITypeParameter typeParameter, ref bool __result)
    {
        try
        {
            __result = __result && FindType(typeParameter) is null;
        }
        catch (Exception e) when (IsSwallowed(e))
        {
        }
    }
}
