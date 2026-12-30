using System;
using Xunit;

namespace ConstGenerics.Tests;

/// <summary>What can be between the <c>&lt;&gt;</c>, and what it's then worth.</summary>
public sealed class ConstantTests
{
    // lang=c#-test
    [Theory]
    [InlineData("int", "400", 400)]
    [InlineData("int", "0", 0)]
    [InlineData("int", "0xFF", 255)]
    [InlineData("int", "'m'", 109)]
    [InlineData("int", "default", 0)]
    [InlineData("char", "'m'", 'm')]
    [InlineData("char", "'\\n'", '\n')]
    [InlineData("bool", "true", true)]
    [InlineData("bool", "false", false)]
    [InlineData("byte", "255", (byte)255)]
    [InlineData("sbyte", "-128", (sbyte)-128)]
    [InlineData("short", "-5", (short)-5)]
    [InlineData("ushort", "65535", (ushort)65535)]
    [InlineData("uint", "4_000_000_000", 4_000_000_000)]
    [InlineData("long", "5", 5L)]
    [InlineData("long", "long.MinValue", long.MinValue)]
    [InlineData("ulong", "0xFFFF_FFFF_FFFF_FFFF", ulong.MaxValue)]
    [InlineData("float", "12.5f", 12.5f)]
    [InlineData("float", "float.NaN", float.NaN)]
    [InlineData("double", "3", 3.0)]
    [InlineData("double", "-0.5", -0.5)]
    [InlineData("string", "\"text\"", "text")]
    [InlineData("string", "\"\"", "")]
    [InlineData("string", "@\"C:\\x\"", @"C:\x")]
    [InlineData("string", "\"\"\"say \"hi\" \u0436\"\"\"", "say \"hi\" \u0436")]
    [InlineData("string", "null", null)]
    [InlineData("int?", "5", 5)]
    [InlineData("int?", "null", null)]
    [InlineData("int?", "default", null)]
    [InlineData("object", "12.5f", 12.5f)]
    [InlineData("object", "null", null)]
    [InlineData("object", "\"boxed\"", "boxed")]
    [InlineData("DayOfWeek", "DayOfWeek.Friday", DayOfWeek.Friday)]
    [InlineData("DayOfWeek", "0", DayOfWeek.Sunday)]
    public void Literals(string type, string constant, object? expected) => Assert.Equal(expected, Language.Evaluate($"new Container<{type}, {constant}>().Get()"));

    // lang=c#-test
    [Theory]
    [InlineData("int", "-1", -1)]
    [InlineData("int", "1 + 2", 3)]
    [InlineData("int", "2 * Limits.Max", 128)]
    [InlineData("int", "Limits.Max", 64)]
    [InlineData("int", "Limits.Max * 2", 128)]
    [InlineData("int", "(Limits.Max + 1)", 65)]
    [InlineData("int", "(Limits.Max > 1 ? 7 : 8)", 7)]
    [InlineData("int", "1 << 4 | 1", 17)]
    [InlineData("int", "~0", -1)]
    [InlineData("int", "(byte)5", 5)]
    [InlineData("int", "int.MaxValue", int.MaxValue)]
    [InlineData("int", "sizeof(int)", 4)]
    [InlineData("int", "Local", 8)]
    [InlineData("bool", "!true", false)]
    [InlineData("string", "nameof(Limits)", "Limits")]
    [InlineData("string", "\"a\" + \"b\"", "ab")]
    public void Expressions(string type, string constant, object? expected) =>
        Assert.Equal(expected, Language.Run($"const int Local = 8; _ = Local; return new Container<{type}, {constant}>().Get();"));

    [Fact]
    public void Decimal() => Assert.Equal(-1.50m, Language.Evaluate("new Container<decimal, -1.50m>().Get()"));

    [Fact]
    public void DefaultOfAStruct() => Assert.Equal(default(DateTime), Language.Evaluate("new Container<DateTime, default>().Get()"));

    [Fact]
    public void AnEnumOfTheProgram() => Assert.Equal("Green Red", Language.Evaluate("new Container<Color, Color.Green>().Get() + \" \" + new Container<object, Color.Red>().Get()"));

    // lang=c#-test
    [Theory]
    [InlineData("Container<int, 'm'>", "Container<int, 109>", true)]
    [InlineData("Container<int, default>", "Container<int, 0>", true)]
    [InlineData("Container<int, 2 + 3>", "Container<int, 5>", true)]
    [InlineData("Container<int, 5>", "Container<int, 6>", false)]
    [InlineData("Container<int, 5>", "Container<long, 5>", false)]
    [InlineData("Container<object, 5>", "Container<object, 5L>", false)]
    public void EqualConstantsMakeTheSameType(string left, string right, bool expected) => Assert.Equal(expected, Language.Evaluate($"typeof({left}) == typeof({right})"));
}
