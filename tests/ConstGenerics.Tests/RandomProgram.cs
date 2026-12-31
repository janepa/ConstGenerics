using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace ConstGenerics.Tests;

/// <summary>
/// A random program, written twice: with const generics, and as ordinary C# that has a class of its own for each set of
/// constants, as a C++ compiler makes them of a template. Both must do the same.
/// </summary>
internal sealed class RandomProgram
{
    /// <summary>Code that contains uses of const generics, which the two programs write in different ways.</summary>
    private delegate string Code(Writer writer);

    /// <summary>A constant and ways to write it. The first is the one for ordinary C#.</summary>
    private sealed record Constant(string Type, params string[] Spellings);

    /// <summary>
    /// An argument: a constant in one of its spellings, a parameter that is passed on, or a calculation with the <c>int</c>
    /// parameter <c>Source</c>.
    /// </summary>
    private sealed record Argument(Constant? Constant, string Text, string? Source = null, Func<int, Constant>? Calculate = null);

    private sealed record Parameter(string Type, string Name);

    /// <summary>A class or a method with constants.</summary>
    private sealed record Template(string Name, Parameter[] Parameters)
    {
        public Code Body { get; set; } = _ => "";

        public string Kind { get; init; } = "class";

        /// <summary>For a method, the class that its argument is an object of.</summary>
        public Template? Argument { get; init; }

        /// <summary>For a method with <c>where T : C1&lt;N + 1></c>, the constants there.</summary>
        public Argument[]? Constraint { get; init; }
    }

    private const string Shared = """
        #pragma warning disable
        using System; using System.Collections.Generic; using System.Linq; using System.Linq.Expressions; using System.Text;
        public enum Color { Red, Green = 5, Blue }
        public static class K { public const int Five = 5; public const string Word = "word", Part = "or"; public const bool Yes = true; public const Color Tint = Color.Green; }
        public static class Named<T> { public const int Five = 5; }
        public static class Text { public static string Of<T>(T value) => typeof(T).Name + Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture); }

        """;

    // lang=c#-test
    private static readonly Constant[] Constants =
    [
        new("int", "0", "default", "0x0", "default(int)", "1 - 1", "(K.Yes ? 0 : 1)", "5 & 2"),
        new("int", "5", "0x5", "0b101", "2 + 3", "10/2", "'\\u0005'", "(byte)5", "K.Five", "(K.Five)", "global::K.Five", "K.Five * -1 * -1", "Named<int>.Five", "Named<int>.Five + 0", "(int)Color.Green", "(K.Five > 3 ? 5 : 0)", "checked(5)", "4 | 1", "5 << 0", "~-6"),
        new("int", "(-1)", "-1", "- 1", "~0", "+-1", "unchecked((int)0xFFFFFFFF)", "K.Five - 6", "K.Five * -1 + 4"),
        new("int", "4", "sizeof(int)", "2 * 2", "1 << 2", "'\\x4'"),
        new("int", "int.MaxValue", "2147483647", "0x7FFF_FFFF"),
        new("int", "int.MinValue", "-2147483648", "1 << 31"),
        new("long", "5000000000L", "5000000000", "5_000_000_000L", "K.Five * 1_000_000_000L"),
        new("long", "5L", "5", "K.Five", "5u"),
        new("byte", "(byte)200", "200", "0xC8", "100 + 100"),
        new("ulong", "ulong.MaxValue", "0xFFFFFFFFFFFFFFFF", "18446744073709551615"),
        new("char", "'x'", "(char)120", "'\\x78'"),
        new("char", "'>'", "'\\u003E'"),
        new("bool", "true", "!false", "K.Yes", "(1 < 2)", "(K.Five == 5 && true)", "true | false"),
        new("bool", "false", "default", "!K.Yes", "(K.Five > 5)", "true ^ true"),
        new("string", "\"\"", "\"\" + \"\"", "@\"\""),
        new("string", "\"word\"", "K.Word", "\"wo\" + \"rd\"", "@\"word\"", "\"\"\"word\"\"\"", "$\"word\"", "$\"w{K.Part}d\"", "(nameof(K.Word) == \"\" ? \"\" : \"word\")"),
        new("string", "\"a,b> \\\"c\\\"\"", "\"a,b\" + \"> \\\"c\\\"\"", "$\"a,b> \\\"c\\\"\""),
        new("string", "null", "default", "(string?)null", "default(string)"),
        new("double", "1.5", "1.5d", "3 / 2.0", "1.5f"),
        new("double", "5.0", "5", "K.Five", "'\\u0005'"),
        new("decimal", "1.50m", "1.5m + 0.00m"),
        new("Color", "Color.Green", "K.Tint", "(Color)5", "global::Color.Green", "Color.Red + 5"),
        new("Color", "Color.Red", "0", "default", "default(Color)"),
    ];

    /// <summary>Calculations with an <c>int</c> parameter that fit all of its values.</summary>
    private static readonly (string Type, string Text, Func<int, Constant> Calculate)[] Calculations =
    [
        ("int", "{0} & 3", n => Int(n & 3)),
        ("int", "{0} ^ 1", n => Int(n ^ 1)),
        ("int", "{0} / 2", n => Int(n / 2)),
        ("int", "{0} % 3 + 1", n => Int(n % 3 + 1)),
        ("int", "K.Five - {0} % 5", n => Int(5 - n % 5)),
        ("int", "({0} > 4 ? 5 : {0})", n => Int(n > 4 ? 5 : n)),
        ("int", "~{0}", n => Int(~n)),
        ("long", "{0} + 1L", n => new("long", $"{n + 1L}L")),
        ("bool", "({0} > 4)", n => new("bool", n > 4 ? "true" : "false")),
        ("bool", "({0} == 5)", n => new("bool", n == 5 ? "true" : "false")),
    ];

    private static readonly string[] Types = [.. Constants.Select(c => c.Type).Distinct()];

    private readonly Random _random;
    private readonly List<Template> _classes = [], _methods = [], _structs = [], _interfaces = [];
    private int _names;

    public RandomProgram(int seed)
    {
        _random = new Random(seed);
        for (int count = _random.Next(3, 8); count > 0; count--)
        {
            if (Chance(40))
            {
                _structs.Add(MakeSimple("struct"));
            }

            if (Chance(40))
            {
                _interfaces.Add(MakeSimple("interface"));
            }

            _classes.Add(MakeClass());
            if (Chance(60))
            {
                _methods.Add(Chance(50) ? MakeMethod() : MakeConstrainedMethod());
            }
        }

        Code main = Statements([], 8, depth: 2);
        var constGenerics = new ConstGenericsWriter();
        ConstGenerics = Shared
            + string.Concat(_structs.Concat(_interfaces).Concat(_classes).Select(c => constGenerics.Declare(c, isMethod: false)))
            + $"public static class Methods {{ {string.Concat(_methods.Select(m => constGenerics.Declare(m, isMethod: true)))} }}\n" + Main(main(constGenerics));
        var ordinary = new OrdinaryWriter();
        string ordinaryMain = Main(main(ordinary));
        Ordinary = Shared + ordinary.Declarations() + ordinaryMain;

        static string Main(string statements) => $"public static class Program {{ public static object Run() {{ var o = new StringBuilder(); int depth = 0; {statements} return o.ToString(); }} }}\n";
    }

    public string ConstGenerics { get; }

    public string Ordinary { get; }

    // ---- Classes and methods

    /// <summary>A struct for a field, or an interface.</summary>
    private Template MakeSimple(string kind)
    {
        Parameter[] parameters = MakeParameters();
        string text = TextOf(parameters, [], 2);
        return new Template($"{(kind == "struct" ? "S" : "I")}{++_names}", parameters)
        {
            Kind = kind,
            Body = _ => $$"""

                {
                    {{(kind == "struct" ? "public int First;" : "")}}
                    public string Tag() => {{text}};
                }

                """,
        };
    }

    private Template MakeClass()
    {
        Parameter[] parameters = MakeParameters();
        var made = new Template($"C{++_names}", parameters);
        Code? parent = _classes.Count > 0 && Chance(30) ? Use(Pick(_classes), parameters) : null;
        Code? shape = _interfaces.Count > 0 && Chance(40) ? Use(Pick(_interfaces), parameters) : null;
        Code? field = _structs.Count > 0 && Chance(40) ? Use(Pick(_structs), parameters) : null;
        string kind = parent is null ? "virtual" : "override";
        string number = Number(parameters, [], 3), text = TextOf(parameters, [], 3), simple = Number(parameters, [], 0), length = Number(parameters);
        Code run = Statements(parameters, 4, depth: 2);
        made.Body = writer => $$"""
            {{(parent is null && shape is null ? "" : " : " + string.Join(", ", new[] { parent, shape }.OfType<Code>().Select(type => type(writer))))}}
            {
                {{(field is null ? "" : $"private {field(writer)} _field;")}}
                public {{(parent is null ? "" : "new ")}}static int Count;
                private static readonly int s_number = {{number}};
                private int _own = 3;
                public Expression<Func<int, int>> Tree = x => x + {{simple}};
                public {{kind}} string Show() => {{text}} + s_number + Tree.Compile()(1){{(field is null ? "" : " + ++_field.First + _field.Tag()")}}{{(shape is null ? "" : $" + (({shape(writer)})this).Tag()")}} + new int[{{length}} & 7].Length;
                public {{kind}} void Run(StringBuilder o, int depth) { if (depth > 3 || o.Length > 5000) return; Func<int, int> own = x => x + depth + _own++; {{run(writer)}} o.Append(own(1)); }
            }

            """;
        return made;
    }

    private Template MakeMethod()
    {
        Template argument = Pick(_classes);
        var made = new Template($"M{++_names}", [.. argument.Parameters.Select(p => new Parameter(p.Type, "X" + p.Name))]) { Argument = argument };
        Code type = writer => writer.Use(argument, [.. made.Parameters.Select(p => new Argument(null, p.Name))]);
        Code run = Statements(made.Parameters, 2, depth: 1);
        made.Body = writer => $"({type(writer)} x) {{ var o = new StringBuilder(); int depth = 3; {run(writer)} return o + x.Show(); }}\n";
        return made;
    }

    /// <summary><c>string M1&lt;T, int N1>(T x) where T : C1&lt;N1 + 1></c></summary>
    private Template MakeConstrainedMethod()
    {
        Template argument = Pick(_classes);
        Parameter[] parameters = MakeParameters();
        var made = new Template($"M{++_names}", parameters) { Argument = argument, Constraint = MakeArguments(argument, parameters) };
        Code run = Statements(parameters, 2, depth: 1);
        made.Body = writer => $"(T x) where T : {writer.Use(argument, made.Constraint)} {{ var o = new StringBuilder(); int depth = 3; {run(writer)} return o + x.Show(); }}\n";
        return made;
    }

    /// <summary>The constants of the constraint, for those of a call.</summary>
    private static Argument[] Replace(Template method, Argument[] arguments)
    {
        return [.. method.Constraint!.Select(inner =>
        {
            if (inner.Constant is not null)
            {
                return inner;
            }

            Argument outer = arguments[Array.FindIndex(method.Parameters, p => p.Name == (inner.Source ?? inner.Text))];
            if (inner.Calculate is not { } calculate)
            {
                return outer;
            }

            string text = inner.Text.Replace(inner.Source!, outer.Constant?.Spellings[0] ?? (outer.Source is null ? outer.Text : $"({outer.Text})"));
            return outer.Constant is { } constant ? new Argument(calculate(NumberOf(constant)), text)
                : new Argument(null, text, outer.Source ?? outer.Text, outer.Calculate is { } first ? n => calculate(NumberOf(first(n))) : calculate);
        })];
    }

    private static int NumberOf(Constant constant) => constant.Spellings[0] switch
    {
        "int.MaxValue" => int.MaxValue,
        "int.MinValue" => int.MinValue,
        var text => int.Parse(text.Trim('(', ')'), CultureInfo.InvariantCulture),
    };

    private Parameter[] MakeParameters() => [.. Enumerable.Range(0, _random.Next(1, 4)).Select(_ => new Parameter(Chance(40) ? "int" : Pick(Types), $"N{++_names}"))];

    /// <summary><c>C1&lt;5, N2&gt;</c></summary>
    private Code Use(Template template, Parameter[] visible)
    {
        Argument[] arguments = MakeArguments(template, visible);
        return writer => writer.Use(template, arguments);
    }

    private static Constant Int(int value) => new("int", value switch
    {
        int.MaxValue => "int.MaxValue",
        int.MinValue => "int.MinValue",
        < 0 => $"({value})",
        _ => $"{value}",
    });

    private Argument[] MakeArguments(Template template, Parameter[] visible) =>
    [
        .. template.Parameters.Select(parameter =>
        {
            Parameter[] numbers = [.. visible.Where(v => v.Type == "int")];
            var calculations = Calculations.Where(c => c.Type == parameter.Type).ToArray();
            if (numbers.Length > 0 && calculations.Length > 0 && Chance(35))
            {
                string source = Pick(numbers).Name;
                (_, string text, Func<int, Constant> calculate) = Pick(calculations);
                return new Argument(null, string.Format(CultureInfo.InvariantCulture, text, source), source, calculate);
            }

            Parameter[] fitting = [.. visible.Where(v => v.Type == parameter.Type)];
            if (fitting.Length > 0 && Chance(50))
            {
                return new Argument(null, Pick(fitting).Name);
            }

            Constant constant = Pick(Constants.Where(c => c.Type == parameter.Type).ToArray());
            return new Argument(constant, Pick(constant.Spellings));
        }),
    ];

    // ---- Statements, which add to the text 'o'

    private Code Statements(Parameter[] visible, int count, int depth, params string[] numbers)
    {
        Code[] statements = [.. Enumerable.Range(0, _random.Next(1, count + 1)).Select(_ => Statement(visible, depth, numbers))];
        return writer => string.Concat(statements.Select(statement => statement(writer)));
    }

    private Code Statement(Parameter[] visible, int depth, string[] numbers)
    {
        string name = $"v{++_names}", number = Number(visible, numbers, 2), condition = Condition(visible, numbers, 2), text = TextOf(visible, numbers, 2);
        Code inner = depth > 0 ? Statements(visible, 2, depth - 1, [.. numbers, name]) : _ => "";
        Parameter[] whole = [.. visible.Where(v => v.Type == "int")];
        if (whole.Length > 0 && Chance(20))
        {
            string constant = Pick(whole).Name;
            return _random.Next(3) switch
            {
                0 => writer => $"o.Append({writer.Is(number, constant)}); ",
                1 => writer => $"o.Append({number} switch {{ {writer.Case(constant)} => 1, > 3 => 2, _ => 3 }}); ",
                _ => writer => $"{{ {writer.Const}int {name} = {constant} & 7; {inner(writer)}o.Append({name}); }} ",
            };
        }

        switch (_random.Next(depth > 0 ? 14 : 8))
        {
            case 0:
                return _ => $"o.Append({number}).Append(';'); ";
            case 1:
                return _ => $"o.Append({text}).Append(';'); ";
            case 2 or 3 when _classes.Count > 0:
            {
                Code type = Use(Pick(_classes), visible);
                return writer => $"{{ {type(writer)} {name} = new(); {name}.Run(o, depth + 1); o.Append({name}.Show()).Append({type(writer)}.Count++); }} ";
            }

            case 4 or 5 when _classes.Count > 0:
            {
                // The same constant is the same type, however it's written.
                Template template = Pick(_classes);
                Code made = Use(template, visible), other = Use(template, visible);
                return writer => $"{{ object {name} = new {made(writer)}(); o.Append({name} is {other(writer)}).Append({name}.GetType() == typeof({other(writer)})).Append({name} is {made(writer)} {{ }} t ? t.Show() : \"\"); }} ";
            }

            case 6 or 7 when _methods.Count > 0:
            {
                Template method = Pick(_methods);
                Argument[] arguments = MakeArguments(method, visible);
                if (method.Constraint is not null)
                {
                    Argument[] constants = Replace(method, arguments);
                    return writer => $"o.Append(Methods.{writer.CallWith(method, writer.Use(method.Argument!, constants), arguments)}(new())); ";
                }

                bool isInferred = Chance(50);
                return writer => $"o.Append(Methods.{writer.Call(method, arguments, isInferred)}(new {writer.Use(method.Argument!, arguments)}())); ";
            }

            case 8:
                return writer => $"if ({condition}) {{ int {name} = 1; {inner(writer)}}} else {{ o.Append('e'); }} ";
            case 9:
                return writer => $"for (int {name} = 0; {name}<({number} & 3); {name}++) {{ {inner(writer)}}} ";
            case 10:
                return writer => $"foreach (int {name} in new[] {{ {number}, 7 }}.Where(x => x>2 || {condition})) {{ {inner(writer)}}} ";
            case 11:
                return writer => $"{{ void {name}L(int {name}) {{ {inner(writer)}}} {name}L({number}); {name}L(2); }} ";
            case 12:
                return writer => $"{{ Action<int> {name}L = {name} => {{ {inner(writer)}}}; {name}L({number}); }} ";
            case 13:
                return writer => $"switch ({number}) {{ case 1 or 5: {{ int {name} = 3; {inner(writer)}break; }} case > 100 when {condition}: o.Append('b'); break; default: o.Append('d'); break; }} ";
            default:
                return _ => $"o.Append({condition}); ";
        }
    }

    // ---- Expressions, in which N1 is the same in both programs

    private string Number(Parameter[] visible) => Number(visible, [], 1);

    private string Number(Parameter[] visible, string[] numbers, int depth)
    {
        string[] names = [.. numbers, .. visible.Where(p => p.Type is "int" or "byte" or "char").Select(p => p.Type == "int" ? p.Name : $"(int){p.Name}")];
        if (depth == 0)
        {
            return names.Length > 0 && Chance(80) ? Pick(names) : Pick(["1", "3", "K.Five"]);
        }

        string a = Number(visible, numbers, depth - 1), b = Number(visible, numbers, depth - 1);
        return _random.Next(10) switch
        {
            0 => $"unchecked({a} + {b})",
            1 => $"unchecked({a} - {b})",
            2 => $"unchecked({a} * {b})",
            3 => $"({a} / ({b} & 7 | 1))",
            4 => $"({a} << {b})",
            5 => $"({a} ^ {b})",
            6 => $"({Condition(visible, numbers, depth - 1)} ? {a} : {b})",
            7 => $"({a} switch {{ 0 => {b}, > 3 and < 300 => 2, _ => 1 }})",
            8 => $"Math.Max({a}, {b})",
            _ => $"((Func<int, int>)(x => unchecked(x + {a})))({b})",
        };
    }

    private string Condition(Parameter[] visible, string[] numbers, int depth)
    {
        string[] names = [.. visible.Where(p => p.Type == "bool").Select(p => p.Name)];
        if (names.Length > 0 && Chance(50))
        {
            return Pick(names);
        }

        string a = Number(visible, numbers, Math.Max(0, depth - 1)), b = Number(visible, numbers, 0);
        return _random.Next(5) switch { 0 => $"({a} < {b})", 1 => $"({a}<{b})", 2 => $"({a} is > 1 and < 50)", 3 => $"!({a} == {b})", _ => $"({a}<{b} && {b}>(2))" };
    }

    private string TextOf(Parameter[] visible, string[] numbers, int depth)
    {
        if (visible.Length > 0 && (depth == 0 || Chance(50)))
        {
            return $"Text.Of({Pick(visible).Name})";
        }

        return depth == 0 ? "\"t\"" : _random.Next(3) switch
        {
            0 => $"({TextOf(visible, numbers, depth - 1)} + {TextOf(visible, numbers, depth - 1)})",
            1 => $"$\"{{{Number(visible, numbers, depth - 1)}}}:{{{TextOf(visible, numbers, depth - 1)}}}\"",
            _ => $"({Condition(visible, numbers, depth - 1)} ? {TextOf(visible, numbers, depth - 1)} : \"n\")",
        };
    }

    private bool Chance(int percent) => _random.Next(100) < percent;

    private T Pick<T>(IReadOnlyList<T> all) => all[_random.Next(all.Count)];

    // ---- The two ways to write it

    private abstract class Writer
    {
        public abstract string Use(Template template, Argument[] arguments);

        public abstract string Call(Template method, Argument[] arguments, bool isInferred);

        /// <summary>A call of a method with a <c>T</c> before its constants.</summary>
        public abstract string CallWith(Template method, string type, Argument[] arguments);

        /// <summary><c>const</c>, where only const generics allow it.</summary>
        public abstract string Const { get; }

        /// <summary>Whether a number is the constant of a parameter.</summary>
        public abstract string Is(string number, string parameter);

        /// <summary>The start of an arm for the constant of a parameter.</summary>
        public abstract string Case(string parameter);
    }

    private sealed class ConstGenericsWriter : Writer
    {
        public string Declare(Template template, bool isMethod) =>
            $"public {(isMethod ? "static string" : template.Kind)} {template.Name}<{(template.Constraint is null ? "" : "T, ")}{string.Join(", ", template.Parameters.Select(p => $"{p.Type} {p.Name}"))}>{template.Body(this)}";

        public override string Use(Template template, Argument[] arguments) => $"{template.Name}<{string.Join(", ", arguments.Select(a => a.Text))}>";

        public override string Call(Template method, Argument[] arguments, bool isInferred) => isInferred ? method.Name : Use(method, arguments);

        public override string CallWith(Template method, string type, Argument[] arguments) => Use(method, arguments).Replace(method.Name + "<", $"{method.Name}<{type}, ");

        public override string Const => "const ";

        public override string Is(string number, string parameter) => $"({number} is {parameter})";

        public override string Case(string parameter) => parameter;
    }

    /// <summary>Writes a class or a method for each set of constants, when the code first uses it.</summary>
    private sealed class OrdinaryWriter : Writer
    {
        private readonly Dictionary<string, string> _names = [];
        private readonly Queue<(Template Template, string Name, Dictionary<string, Constant> Values)> _missing = new();
        private readonly StringBuilder _classes = new(), _methods = new();
        private Dictionary<string, Constant> _values = [];

        public string Declarations()
        {
            while (_missing.TryDequeue(out var next))
            {
                _values = next.Values;
                string body = next.Template.Body(this);
                bool isMethod = next.Template.Argument is not null;
                string start = isMethod ? " { " : "\n{\n";
                string values = string.Concat(next.Template.Parameters.Select(p => isMethod
                    ? $"{p.Type} {p.Name} = {_values[p.Name].Spellings[0]}; "
                    : $"    private static {p.Type} {p.Name} => {_values[p.Name].Spellings[0]};\n"));
                int at = body.ReplaceLineEndings("\n").IndexOf(start, StringComparison.Ordinal) + start.Length;
                (isMethod ? _methods : _classes).Append($"public {(isMethod ? "static string" : next.Template.Kind)} {next.Name}{(next.Template.Constraint is null ? "" : "<T>")}{body.ReplaceLineEndings("\n").Insert(at, values)}");
            }

            return $"{_classes}public static class Methods {{ {_methods} }}\n";
        }

        public override string Use(Template template, Argument[] arguments)
        {
            Constant[] constants = [.. arguments.Select(a => a.Constant ?? a.Calculate?.Invoke(NumberOf(_values[a.Source!])) ?? _values[a.Text])];
            string key = $"{template.Name}|{string.Join("|", constants.Select(c => $"{c.Type} {c.Spellings[0]}"))}";
            if (!_names.TryGetValue(key, out string? name))
            {
                _names[key] = name = $"{template.Name}_{_names.Count}";
                _missing.Enqueue((template, name, template.Parameters.Zip(constants).ToDictionary(p => p.First.Name, p => p.Second)));
            }

            return name;
        }

        public override string Call(Template method, Argument[] arguments, bool isInferred) => Use(method, arguments);

        public override string CallWith(Template method, string type, Argument[] arguments) => $"{Use(method, arguments)}<{type}>";

        public override string Const => "";

        public override string Is(string number, string parameter) => $"({number} == {parameter})";

        public override string Case(string parameter) => $"var same when same == {parameter}";
    }
}
