using System;
using System.Globalization;
using System.Linq;
using JetBrains.ReSharper.Psi;
using JetBrains.ReSharper.Psi.CSharp;

namespace ConstGenerics.Rider;

/// <summary>How a constant looks in code, as in <c>Constants.Display</c> of the compiler extension.</summary>
internal static class ConstantText
{
    public static string? Of(IType? type) =>
        Constants.TryDecode(type, out object value, out IType? enumType) ? Of(value, enumType)
        : Calculations.IsCalculation(type) ? Calculations.Display(type!)
        : null;

    public static string Of(object value, IType? enumType)
    {
        if (enumType?.GetScalarType()?.GetTypeElement() is IEnum { ShortName: var name } element)
        {
            IField? member = element.EnumMembers.FirstOrDefault(m => Equals(m.ConstantValue.Value, value));
            return member is null ? $"({name}){value}" : $"{name}.{member.ShortName}";
        }

        CultureInfo culture = CultureInfo.InvariantCulture;
        return value switch
        {
            bool b => b ? "true" : "false",
            string s => $"\"{string.Concat(s.Select(c => Escape(c, '"')))}\"",
            char c => $"'{Escape(c, '\'')}'",
            float f => f.ToString("R", culture) + "f",
            double d => d.ToString("R", culture) is var text && text.All(c => char.IsDigit(c) || c == '-') ? text + "d" : text,
            decimal m => m.ToString(culture) + "m",
            uint u => u + "u",
            long l => l + "L",
            ulong u => u + "ul",
            _ when value == Constants.Null => "null",
            _ when value == Constants.Default => "default",
            _ => Convert.ToString(value, culture)!,
        };
    }

    /// <summary>A type or a constant, for a message.</summary>
    public static string Show(IType type) => type.GetPresentableName(CSharpLanguage.Instance!);

    private static string Escape(char character, char quote) => character switch
    {
        '\\' => @"\\",
        '\n' => @"\n",
        '\r' => @"\r",
        '\t' => @"\t",
        '\0' => @"\0",
        _ when character == quote => "\\" + quote,
        _ when char.IsControl(character) => $"\\u{(int)character:x4}",
        _ => character.ToString(),
    };
}
