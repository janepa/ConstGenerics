using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace ConstGenerics.Tests.Shared;

/// <summary>
/// A solution with projects that use the freshly packed package, and some that don't. A line that must be reported ends with
/// <c>//! error</c>.
/// </summary>
internal sealed class SampleSolution
{
    /// <summary>A library with const generics.</summary>
    public const string Library = "Library";

    /// <summary>An application that uses the library, which a test debugs (WinExe: without a window).</summary>
    public const string Started = "Started";

    /// <summary>Uses a library that was built before: <see cref="Binary"/>.</summary>
    public const string Compiled = "Compiled";

    /// <summary>All kinds of declarations, constants and uses, without a mistake.</summary>
    public const string Everything = "Everything";

    /// <summary>Const generics together with the other features of C#: the code of the unit tests that run them.</summary>
    public const string Combinations = "Combinations";

    /// <summary>The examples in <c>samples</c>, which have a file each.</summary>
    public const string Examples = "Examples";

    /// <summary>A random program, the same each time. The unit tests run many of them.</summary>
    public const string Random = "Random";

    /// <summary>Mistakes with const generics.</summary>
    public const string Invalid = "Invalid";

    /// <summary>Const generics in a project without the package, next to ordinary code.</summary>
    public const string NoPackage = "NoPackage";

    /// <summary>Its package reference is removed and added.</summary>
    public const string Toggled = "Toggled";

    /// <summary>Its code is edited, in <c>Edited.cs</c>.</summary>
    public const string Edited = "Edited";

    private const string Reference = "<PackageReference Include=\"ConstGenerics\" Version=\"$(PackageUnderTest)\" />";

    /// <summary>Isn't in the solution. In the compiled code, <c>Rows + 1</c> isn't in the types that .NET sees.</summary>
    private const string Binary = /*lang=c#-test*/ """
        namespace Binary;

        public class Grid<int Rows, int Columns>
        {
            public Grid<Rows, Columns * 2>? Wide;
            public Grid<Rows + 1, Columns> AddRow() => new();
            public int Join(Grid<Rows + 1, Columns> taller, int extra) => Rows + extra;
        }
        """;

    private static readonly string ExamplesFolder = Path.Combine(Repository.Folder, "samples", "ConstGenerics.Examples");

    private static readonly Dictionary<string, (string Items, string File, string Code)> Projects = new()
    {
        [Library] = (Reference, "Library.cs", /*lang=c#-test*/ """
            namespace Lib;

            public class Container<T, T Value> { public T Get() => Value; }

            public class Response<T, int Status>(T body)
            {
                public T Body => body;
                public int Code => Status;
                public bool IsError => Status >= 400;
            }

            public class Buffer<T, int Size>
            {
                private readonly T[] _items = new T[Size];
                public int Length => Size;
                public ref T this[int i] => ref _items[i];
            }

            public static class Tools { public static int Twice<int N>() => N * 2; }
            """),
        [Started] = ("<ProjectReference Include=\"../Library/Library.csproj\" />", "Program.cs", /*lang=c#-test*/ """
            using System;
            using Lib;

            public static class Program
            {
                private const int Max = 64;
                private static Buffer<byte, 2 * Max>? _buffer;

                public static void Main()
                {
                    var response = new Response<string, 404>("missing");
                    int code = response.Code;
                    object text = new Container<object, "text">().Get();
                    _buffer = new();
                    int sum = Tools.Twice<21>() + _buffer.Length + new Container<int, 'm'>().Get();
                    Console.WriteLine($"{code} {text} {sum} {new Container<string?, null>().Get()}"); // stop here
                }
            }
            """),
        [Compiled] = (Reference + "<Reference Include=\"../Binary/bin/Debug/net11.0/Binary.dll\" />", "Compiled.cs", /*lang=c#-test*/ """
            using Binary;

            public static class Uses
            {
                public static Grid<3, 2> Taller() => new Grid<2, 2>().AddRow();
                public static Grid<4, 2> TwoMore() => new Grid<2, 2>().AddRow().AddRow();
                public static Grid<N + 1, 4>? Wide<int N>() => new Grid<N, 2>().AddRow().Wide;
                public static int Joined() => new Grid<2, 2>().Join(new Grid<3, 2>(), 5);
                public static Grid<4, 2> Wrong() => new Grid<2, 2>().AddRow(); //! error
            }
            """),
        [Everything] = (Reference, "Everything.cs", /*lang=c#-test*/ """
            using System;
            using System.Collections.Generic;
            using System.Linq;

            namespace All;

            public class Container<T, T Value> { public T Get() => Value; }
            public class Response<T, int Status>(T body) { public T Body => body; public int Code => Status; public bool IsError => Status >= 400; }
            public struct Size<int N> { public int Number => N; }
            public record Named<string Name, int N>(int X) { public string Text => Name + N + X + Name.Length + Name[0]; }
            public interface IVersioned<int V> { int Version => V; }
            public class Versioned : IVersioned<7>;
            public delegate int Scale<int Factor>(int x);
            public class Base<int Max> { public virtual string Info() => "max " + Max; }
            public class Derived : Base<8> { public override string Info() => "A " + base.Info(); }
            public class Outer<int A> { public class Inner<int B> { public int Product => A * B; } }
            public class Reference<T, int N> where T : class { public T? Item; public int P => N; }
            public partial class Parts<int N>;
            public partial class Parts<int N> { public int P => N; }
            public class Planned<DayOfWeek Day> { public string Text => Day.ToString(); public bool IsWeekend => Day is DayOfWeek.Saturday or DayOfWeek.Sunday; }
            [AttributeUsage(AttributeTargets.Class)] public class LimitAttribute<int N> : Attribute { public int Max => N; }
            [AttributeUsage(AttributeTargets.GenericParameter)] public class MarkAttribute : Attribute;
            [Limit<5>] public class Marked<[Mark] int N> { public int P => N; }
            public static class Counter<int N> { private static int s_n; public static int Next() => ++s_n + N; }
            public static class Shifts { public static int Shift<int N>(this int x) => x + N; }

            public static class Handler
            {
                public static string Handle(Response<string, 200> response) => response.Body;
                public static string Handle(Response<string, 404> response) => "Try another page" + response.Code;
            }

            public class Matrix<int Rows, int Columns>
            {
                private readonly double[] _cells = new double[Rows * Columns];

                public Matrix<Rows, Other> Times<int Other>(Matrix<Columns, Other> right)
                {
                    var result = new Matrix<Rows, Other>();
                    for (int row = 0; row < Rows; row++)
                        for (int column = 0; column < Other; column++)
                            for (int i = 0; i < Columns; i++)
                                result._cells[row * Other + column] += _cells[row * Columns + i] * right._cells[i * Other + column];
                    return result;
                }

                public override string ToString() => $"{Rows}x{Columns}: {string.Join(" ", _cells)}";
            }

            public class Packet
            {
                private const int Header = 16;
                public Container<int, Header>? One;
                public Container<int, 2 * Header>? Two;
                public Container<int, Header * 2 + 1>? Three;
                public Container<int, (Header > 8 ? 1 : 0)>? Four;
                public Container<string, "a" + "b">? Five;
                public Container<int, -5>? Six;
                public Container<int, ~5 & 0xFF | 1 << 4 ^ 3>? Seven;
                public Container<bool, !false>? Eight;
                public Container<byte, (byte)5>? Nine;
                public Container<int, int.MaxValue>? Ten;
                public Container<int, sizeof(long)>? Eleven;
                public Container<string, nameof(Packet)>? Twelve;
                public Container<string, @"c:\temp">? Thirteen;
                public Container<DayOfWeek, DayOfWeek.Friday>? Fourteen;
                public Container<int?, 5>? Fifteen;
                public Container<int?, null>? Sixteen;
                public Container<decimal, 1.5m>? Seventeen;
                public Container<long, 5>? Eighteen;
                public Container<double, 1e3>? Nineteen;
                public Container<object, DayOfWeek.Monday>? Twenty;
                public Container<char, '\n'>? TwentyOne;
                public Container<DateTime, default>? TwentyTwo;
                public Dictionary<string, List<Container<int, 5>>>? Nested;
                public Container<int, 5>[]? Array;
                public (Container<int, 5> First, Container<int, 6> Second) Pair;
            }

            public static class Uses
            {
                public static int SizeOf<int Rows, int Columns>(Matrix<Rows, Columns> matrix) => Rows * Columns + matrix.GetHashCode();
                public static int Twice<int N>() => N * 2;
                public static T Same<T, T Value>() => Value;

                public static object[] All(object o)
                {
                    var response = new Response<string, 404>("Nothing here");
                    var a = new Matrix<2, 3>();
                    Matrix<2, 4> product = a.Times(new Matrix<3, 4>());
                    int Add<int N>(int x) => x + N;
                    Container<int, 5> five = new();
                    Container<int, 'm'> same = new Container<int, 109>();
                    Container<int, 2 + 3> sum = five;
                    string kind = o switch { Container<int, 4> => "four", Container<int, 5> { } => "five", _ => "?" };
                    if (o is Container<int, 5> found && a.ToString().Length > 5)
                    {
                        kind += found.Get();
                    }

                    return
                    [
                        Handler.Handle(response), response.IsError, product, SizeOf(a), Twice<21>(), Twice<'m'>(), Same<string, "v">(), Same<object?, null>(),
                        Add<5>(10), 5.Shift<7>(), ((Func<int>)Twice<4>)(), ((Scale<10>)(x => x * 10))(3), Counter<1>.Next() + Counter<2>.Next(),
                        new Outer<2>.Inner<3>().Product, new Size<5>().Number, new Named<"x", 1>(2).Text, ((IVersioned<7>)new Versioned()).Version, new Derived().Info(),
                        new Reference<string, 5>().P, new Parts<5>().P, new Planned<DayOfWeek.Friday>().Text, new Marked<5>().P, same, sum, kind,
                        o is Container<int, 6>, (o as Container<int, 6>) == null, typeof(Container<,>), typeof(Container<int, 5>).Name, default(Container<int, 5>) == null,
                        new List<Container<int, 5>> { new(), new() }.Sum(x => x.Get()), new Container<int, 5>[] { new() }[0].Get(), new Container<object, 12.5f>().Get(),
                    ];
                }
            }
            """),
        [Invalid] = (Reference, "Invalid.cs", /*lang=c#-test*/ """
            using System.Collections.Generic;

            public class Container<T, T Value> { public T Get() => Value; }
            public class Response<T, int Status> { public int Code => Status; }
            public class Matrix<int Rows, int Columns> { public Matrix<Rows + 1, Columns> AddRow() => new(); }
            public class Grown<int N> : Response<int, N + 1>; //! error

            public class Mistakes
            {
                public Container<int, 400>? Fine;
                public Container<int, "text">? Text; //! error
                public Container<int, null>? Null; //! error
                public Container<object, null>? OnlyAWarning;
                public Container<byte, 256>? TooBig; //! error
                public Response<int, int>? Type; //! error
                public List<5>? List; //! error
                public Container<string, "a" + "b">? AlsoFine;
                public Container<int, 5> Other = new Container<int, 6>(); //! error
                public Matrix<3, 2> Taller = new Matrix<2, 2>().AddRow();
                public Matrix<4, 2> NotTaller = new Matrix<2, 2>().AddRow(); //! error
            }
            """),
        [NoPackage] = ("", "NoPackage.cs", /*lang=c#-test*/ """
            using System.Collections.Generic;

            public class Ordinary
            {
                public bool Compare(int a, int b) => a < 5 && b > 6;
                public List<int> List = new List<int>();
            }

            public class Response<T, N> { }

            public class Mistakes
            {
                public Response<int, 404>? Constant; //! error
            }
            """),
        [Toggled] = (Reference, "Toggled.cs", /*lang=c#-test*/ """
            public class Buffer<T, int Size> { public int Length => Size; }
            public static class Uses { public static int Length => new Buffer<byte, 256>().Length; }
            """),
        [Edited] = (Reference, "Edited.cs", /*lang=c#-test*/ """
            public class Limited<T, int Capacity>
            {
                public int Limit => Capacity;
                // inside
            }

            public static class Limits { public const int Largest = 64; }

            public static class Uses
            {
                private static Limited<byte, Limits.Largest>? s_field;

                public static int Run()
                {
                    var limited = new Limited<string, 8>();
                    // more
                    return limited.Limit + (s_field?.Limit ?? 0);
                }
            }
            """),
    };

    static SampleSolution()
    {
        const string LatestSyntax = Reference + "</ItemGroup><PropertyGroup><LangVersion>preview</LangVersion><AllowUnsafeBlocks>true</AllowUnsafeBlocks></PropertyGroup><ItemGroup>";
        Projects.Add(Combinations, (LatestSyntax, "Combinations.cs", Shared.Combinations.AsOneFile()));
        Projects.Add(Examples, (Reference, "Program.cs", File.ReadAllText(Path.Combine(ExamplesFolder, "Program.cs"))));
        Projects.Add(Random, (LatestSyntax, "Random.cs", new RandomProgram(7).ConstGenerics));
    }

    private readonly string[] _projects;
    private readonly string _folder;
    private readonly string _version;

    /// <param name="projects">The names of the projects, or none for all.</param>
    public SampleSolution(string name, params string[] projects)
    {
        _projects = projects.Length > 0 ? projects : [.. Projects.Keys];
        _version = Package.Version;
        _folder = Package.CreateFolder(name);
        foreach (string project in _projects)
        {
            (string items, string file, string code) = Projects[project];
            Directory.CreateDirectory(Path.Combine(_folder, project));
            WriteProject(project, items);
            File.WriteAllText(PathOf(project, file), code);
            foreach (string other in OtherFiles(project))
            {
                File.Copy(Path.Combine(ExamplesFolder, other), PathOf(project, other));
            }
        }

        if (_projects.Contains(Compiled))
        {
            Directory.CreateDirectory(Path.Combine(_folder, "Binary"));
            WriteProject("Binary", Reference);
            File.WriteAllText(PathOf("Binary", "Binary.cs"), Binary);
            Run($"build \"{PathOf("Binary", "Binary.csproj")}\"");
        }

        FullName = Path.Combine(_folder, "Samples.slnx");
        File.WriteAllText(FullName, $"<Solution>{string.Concat(_projects.Select(p => $"<Project Path=\"{p}/{p}.csproj\" />"))}</Solution>");
        Run($"restore \"{FullName}\"");

        static void Run(string arguments)
        {
            (int exitCode, string output) = Package.Run(arguments);
            if (exitCode != 0)
            {
                throw new InvalidOperationException(output);
            }
        }
    }

    public string FullName { get; }

    public IEnumerable<string> SourceFiles => _projects.SelectMany(p => OtherFiles(p).Prepend(Projects[p].File).Select(file => PathOf(p, file)));

    private static IEnumerable<string> OtherFiles(string project) => project == Examples
        ? Directory.GetFiles(ExamplesFolder, "*.cs").Select(file => Path.GetFileName(file)).Where(file => file != "Program.cs")
        : [];

    /// <summary>What must be reported in the code as it is.</summary>
    public IEnumerable<Problem> Expected =>
        from project in _projects
        from line in Projects[project].Code.Split('\n').Select((text, index) => (Text: text, Number: index + 1))
        where line.Text.Contains("//! error", StringComparison.Ordinal)
        select new Problem(project, Projects[project].File, line.Number);

    /// <summary>What ordinary C# reports in <see cref="Toggled"/>: the declaration and the use.</summary>
    public IEnumerable<Problem> InToggledWithoutPackage => [new(Toggled, "Toggled.cs", 1), new(Toggled, "Toggled.cs", 2)];

    public string PathOf(string project, string file) => Path.Combine(_folder, project, file);

    /// <summary>Saves the project <see cref="Toggled"/>, as an editor does.</summary>
    public void ReferencePackage(PackageReference how) => WriteProject(Toggled, how switch
    {
        PackageReference.Installed => Reference,
        PackageReference.Updated => Reference.Replace("$(PackageUnderTest)", Package.UpdatedVersion),
        PackageReference.Failing => Reference.Replace("$(PackageUnderTest)", Package.FailingVersion),
        PackageReference.CommentedOut => $"<!-- {Reference} -->",
        _ => "",
    });

    private void WriteProject(string project, string items) => File.WriteAllText(PathOf(project, project + ".csproj"), $"""
        <Project Sdk="Microsoft.NET.Sdk">
          <PropertyGroup>
            <TargetFramework>net11.0</TargetFramework>
            <Nullable>enable</Nullable>
            <OutputType>{(project switch { Started => "WinExe", Examples => "Exe", _ => "Library" })}</OutputType>
          </PropertyGroup>
          <ItemGroup>
            {items.Replace("$(PackageUnderTest)", _version)}
          </ItemGroup>
        </Project>
        """);
}

internal enum PackageReference
{
    Installed,
    Updated,

    /// <summary>A version that can't extend the compiler: see <see cref="Package.MakeFail"/>.</summary>
    Failing,
    CommentedOut,
    Removed,
}

/// <summary>A line with an error.</summary>
internal sealed record Problem(string Project, string File, int Line);
