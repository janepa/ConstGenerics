using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace ConstGenerics.Tests;

/// <summary>Compiles code with the extended compiler, in this process, and runs it.</summary>
internal static class Language
{
    /// <summary>
    /// With <see cref="StringSyntaxAttribute"/> on a parameter or a constant, the editor shows the text as C#. For other strings,
    /// such as those in an <c>[InlineData]</c>, a comment does it: <c>lang=c#-test</c>, above the test or before the string.
    /// </summary>
    public const string CSharp = "C#-test";

    /// <summary>What most tests use.</summary>
    [StringSyntax(CSharp)]
    public const string Prelude = """
        using System; using System.Collections.Generic; using System.Linq;
        public class Container<T, T Value> { public T Get() => Value; }
        public class Buffer<T, int Size> { public int Length => Size; }
        public static class Tools { public static int Twice<int N>() => N * 2; public static T Same<T, T V>() => V; public static int SizeOf<T, int N>(Buffer<T, N> buffer) => N; }
        public static class Limits { public const int Max = 64; public static readonly int NotConst = 5; }
        public enum Color { Red, Green = 5 }

        """;

    /// <summary>With the package.</summary>
    public static readonly CSharpParseOptions Installed = new CSharpParseOptions(LanguageVersion.Latest).WithPreprocessorSymbols(Names.Symbol);

    /// <summary>Without the package.</summary>
    public static readonly CSharpParseOptions Ordinary = Installed.WithPreprocessorSymbols();

    private static readonly MetadataReference[] References =
    [
        .. ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Where(path => Path.GetFileName(path).StartsWith("System.", StringComparison.Ordinal) || Path.GetFileName(path) is "ConstGenerics.dll" or "Microsoft.CSharp.dll")
            .Select(path => MetadataReference.CreateFromFile(path)),
    ];

    /// <summary>Extends the compiler, after <see cref="OrdinaryCodeTests"/> has seen what it does without that.</summary>
    [ModuleInitializer]
    internal static void Extend()
    {
        // Editors have this assembly loaded before the compiler is extended.
        RuntimeHelpers.RunClassConstructor(typeof(Microsoft.CodeAnalysis.CSharp.Formatting.CSharpFormattingOptions).TypeHandle);
        OrdinaryCodeTests.CompileBefore();
        bool likeEditor = double.TryParse(Environment.GetEnvironmentVariable("CONST_GENERICS_WARM_UP"), CultureInfo.InvariantCulture, out double seconds);
        if (likeEditor)
        {
            WarmUp(TimeSpan.FromSeconds(seconds));
        }

        if (CompilerExtension.Apply(inEditor: likeEditor) is { } reason)
        {
            throw new InvalidOperationException(reason);
        }
    }

    /// <summary>
    /// Uses the compiler for a while, as an editor does before it's extended. .NET then compiles its methods again, and copies small ones
    /// into those that call them. A patch doesn't reach such a copy.
    /// </summary>
    private static void WarmUp(TimeSpan time)
    {
        for (var clock = Stopwatch.StartNew(); clock.Elapsed < time;)
        {
            var image = new MemoryStream();
            Assert.True(Compile("""
                using System.Collections.Generic;
                public interface IRow<T> { int Read<U>(U row) where U : IRow<T>; }
                public class Row<T> : IRow<T> { public virtual int Read<U>(U row) where U : IRow<T> => 1; public class Inner<V> where V : List<T> { public V? Value; public T? Other { get; set; } } }
                public struct Pair<T, U> where T : struct where U : IEnumerable<T> { public T First; public U Second; }
                """, Ordinary).Emit(image).Success);
            Assert.True(Compile("""
                using System.Collections.Generic; using System.Linq;
                public class Own<A, B> : Row<B> { public override int Read<U>(U row) => row.Read(this) + new Inner<List<B>>().Value!.Count; }
                public class Use { public Pair<int, List<int>> Pair; public object Get(Own<int, string> own) => own.Read(new Row<string>()) switch { 1 => Pair.Second.Select(x => x + 1).ToList(), var n => new Dictionary<int, string>() }; }
                """, Ordinary, MetadataReference.CreateFromImage(image.ToArray())).Emit(new MemoryStream()).Success);

            // An editor also looks at all types of the libraries, for its lists.
            var library = MetadataReference.CreateFromImage(File.ReadAllBytes(typeof(Enumerable).Assembly.Location));
            var compilation = CSharpCompilation.Create("Libraries", references: [library, .. References.Where(r => Path.GetFileName(r.Display) != "System.Linq.dll")]);
            Look(((IAssemblySymbol)compilation.GetAssemblyOrModuleSymbol(library)!).GlobalNamespace);
        }

        static void Look(INamespaceOrTypeSymbol parent)
        {
            foreach (ISymbol member in parent.GetMembers())
            {
                _ = member.ToDisplayString();
                _ = member.HasUnsupportedMetadata;
                if (member is INamedTypeSymbol type)
                {
                    _ = (type.BaseType, type.AllInterfaces, type.TypeArguments, type.TypeParameters.Select(p => p.ConstraintTypes).Count());
                }

                if (member is INamespaceOrTypeSymbol inner)
                {
                    Look(inner);
                }
            }
        }
    }

    public static CSharpCompilation Compile([StringSyntax(CSharp)] string code, CSharpParseOptions? options = null, params MetadataReference[] libraries) => CSharpCompilation.Create(
        $"Test{Guid.NewGuid():N}",
        [CSharpSyntaxTree.ParseText(code, options ?? Installed)],
        [.. References, .. libraries],
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable, allowUnsafe: true));

    /// <summary>The errors and warnings, without those about the unused members that tests have.</summary>
    public static IEnumerable<string> Problems(CSharpCompilation compilation)
    {
        using var output = new MemoryStream();
        List<string> problems = [.. compilation.Emit(output).Diagnostics
            .Where(d => d.Severity >= DiagnosticSeverity.Warning && d.Id is not ("CS0169" or "CS0414" or "CS0649" or "CS8618"))
            .Select(d => $"{d.Id} {d.GetMessage()}")];
        Assert.Null(CompilerExtension.SwallowedException);
        return problems;
    }

    /// <summary>The value of an expression.</summary>
    public static object? Evaluate([StringSyntax(CSharp)] string expression, [StringSyntax(CSharp)] string declarations = "") => Run($"return {expression};", declarations);

    /// <summary>What some statements return.</summary>
    public static object? Run([StringSyntax(CSharp)] string statements, [StringSyntax(CSharp)] string declarations = "") =>
        Load(Compile($"{Prelude}{declarations}\npublic static class Program {{ public static object? Run() {{ {statements} }} }}")).GetType("Program")!.GetMethod("Run")!.Invoke(null, null);

    /// <summary>What a whole program returns.</summary>
    public static object? RunProgram(string code, CSharpParseOptions options) => Load(Compile(code, options)).GetType("Program")!.GetMethod("Run")!.Invoke(null, null);

    public static Assembly Load(CSharpCompilation compilation)
    {
        using var output = new MemoryStream();
        Assert.Empty(compilation.Emit(output).Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error));
        Assert.Null(CompilerExtension.SwallowedException);
        return AssemblyLoadContext.Default.LoadFromStream(new MemoryStream(output.ToArray()));
    }
}
