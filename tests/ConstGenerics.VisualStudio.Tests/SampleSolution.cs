using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ConstGenerics.Tests.Shared;

namespace ConstGenerics.VisualStudio.Tests;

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

    /// <summary>Mistakes with const generics.</summary>
    public const string Invalid = "Invalid";

    /// <summary>Const generics in a project without the package, next to ordinary code.</summary>
    public const string NoPackage = "NoPackage";

    /// <summary>Its package reference is removed and added.</summary>
    public const string Toggled = "Toggled";

    /// <summary>Its code is edited, in <c>Edited.cs</c>.</summary>
    public const string Edited = "Edited";

    private const string Reference = "<PackageReference Include=\"ConstGenerics\" Version=\"$(PackageUnderTest)\" />";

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
                    Console.WriteLine($"{code} {text} {sum} {new Container<string, null>().Get()}"); // stop here
                }
            }
            """),
        [Invalid] = (Reference, "Invalid.cs", /*lang=c#-test*/ """
            using System.Collections.Generic;

            public class Container<T, T Value> { public T Get() => Value; }
            public class Response<T, int Status> { public int Code => Status; }

            public class Mistakes
            {
                public Container<int, 400>? Fine;
                public Container<int, "text">? Text; //! error
                public Container<int, null>? Null; //! error
                public Container<byte, 256>? TooBig; //! error
                public Response<int, int>? Type; //! error
                public List<5>? List; //! error
                public Container<string, "a" + "b">? AlsoFine;
                public Container<int, 5> Other = new Container<int, 6>(); //! error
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
        }

        FullName = Path.Combine(_folder, "Samples.slnx");
        File.WriteAllText(FullName, $"<Solution>{string.Concat(_projects.Select(p => $"<Project Path=\"{p}/{p}.csproj\" />"))}</Solution>");
        (int exitCode, string output) = Package.Run($"restore \"{FullName}\"");
        if (exitCode != 0)
        {
            throw new InvalidOperationException(output);
        }
    }

    public string FullName { get; }

    public IEnumerable<string> SourceFiles => _projects.Select(p => PathOf(p, Projects[p].File));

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
        PackageReference.CommentedOut => $"<!-- {Reference} -->",
        _ => "",
    });

    private void WriteProject(string project, string items) => File.WriteAllText(PathOf(project, project + ".csproj"), $"""
        <Project Sdk="Microsoft.NET.Sdk">
          <PropertyGroup>
            <TargetFramework>net11.0</TargetFramework>
            <Nullable>enable</Nullable>
            <OutputType>{(project == Started ? "WinExe" : "Library")}</OutputType>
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
    CommentedOut,
    Removed,
}

/// <summary>A line with an error.</summary>
internal sealed record Problem(string Project, string File, int Line);
