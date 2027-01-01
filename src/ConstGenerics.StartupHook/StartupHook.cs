using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using ConstGenerics;

/// <summary>
/// Extends the compiler with <c>ConstGenerics.CompilerExtension</c>. The .NET runtime calls <see cref="Initialize"/>:
/// <list type="bullet">
/// <item>when the compiler (csc) or its server (VBCSCompiler) starts, because of the variable <c>DOTNET_STARTUP_HOOKS</c>;</item>
/// <item>when another program that compiles the project's code starts in a build with that variable, such as the source rewriter of
/// another package. The package's targets put the variable into <c>CscEnvironment</c>;</item>
/// <item>in the compiler service of an editor, which is running already, because <c>ConstGenerics.BuildTasks</c> asks the runtime to.
/// It asks again when the package was updated.</item>
/// </list>
/// </summary>
/// <remarks>.NET prescribes the name of this class and of its method, and that it has no namespace.</remarks>
internal static class StartupHook
{
    private const string Compiler = "Microsoft.CodeAnalysis.CSharp";

    private static readonly object Lock = new();
    private static readonly HashSet<string> Tried = new(StringComparer.OrdinalIgnoreCase);
    private static string s_hook = typeof(StartupHook).Assembly.Location;
    private static Assembly? s_compiler;
    private static bool s_isWaiting;

    public static void Initialize()
    {
        Log.Write($"startup hook {s_hook} in {Environment.GetCommandLineArgs()[0]}");
        try
        {
            switch (Path.GetFileNameWithoutExtension(Environment.GetCommandLineArgs()[0]))
            {
                case "VBCSCompiler":
                    // It can start several compilations at once, so the compiler has to be extended before the first.
                    Extend(AssemblyLoadContext.Default.LoadFromAssemblyName(new AssemblyName(Compiler)), inEditor: false);
                    break;
                case "csc":
                    // It usually passes its work on to the server. Extending the compiler takes longer than most compilations, so
                    // only when it has to do the work itself.
                    if (!ExtendBeforeCompiling())
                    {
                        ExtendWhenLoaded(inEditor: false);
                    }

                    break;
                case var _ when Environment.GetEnvironmentVariable("DOTNET_STARTUP_HOOKS")?.Contains(Path.GetFileName(s_hook), StringComparison.OrdinalIgnoreCase) == true:
                    ExtendWhenLoaded(inEditor: false);
                    break;
                default:
                    lock (Lock)
                    {
                        s_hook = FindNewestHook() ?? s_hook;
                    }

                    ExtendWhenLoaded(inEditor: true);
                    break;
            }
        }
        catch (Exception e)
        {
            Log.Write("startup hook FAILED: " + e); // the analyzer reports CG0001
        }
    }

    /// <summary>The hook of the version that asked last, which <c>ConstGenerics.BuildTasks</c> writes to a file.</summary>
    private static string? FindNewestHook()
    {
        using Process process = Process.GetCurrentProcess();
        string file = Path.Combine(Path.GetTempPath(), Names.TemporaryFolder, $"{process.Id}-{process.StartTime.ToFileTimeUtc()}.asked");
        return File.Exists(file) ? File.ReadLines(file).LastOrDefault(File.Exists) : null;
    }

    /// <summary>
    /// The program csc has the method that compiles without a server in a field: the C# compiler makes one for each delegate of a
    /// static method. It only fills the field if it is empty, so this puts a method there that extends the compiler first.
    /// </summary>
    /// <returns>False if this version of csc is different.</returns>
    private static bool ExtendBeforeCompiling()
    {
        const BindingFlags Any = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        Assembly csc = AssemblyLoadContext.Default.LoadFromAssemblyName(new AssemblyName("csc"));
        FieldInfo? field = csc.GetType(Compiler + ".CommandLine.Program")?.GetNestedType("<>O", Any)?.GetFields(Any)
            .SingleOrDefault(f => f.FieldType.Name == "CompileFunc");
        MethodInfo? run = csc.GetType(Compiler + ".CommandLine.Csc")?.GetMethod("Run", Any);
        if (field is null || run?.GetParameters() is not [_, { ParameterType: var paths }, _, _])
        {
            return false;
        }

        MethodInfo compile = typeof(StartupHook).GetMethod(nameof(Compile), Any)!.MakeGenericMethod(paths);
        if (Delegate.CreateDelegate(field.FieldType, run, compile, throwOnBindFailure: false) is not { } function)
        {
            return false;
        }

        field.SetValue(null, function);
        return true;
    }

    private static int Compile<TPaths>(MethodInfo run, string[] arguments, TPaths paths, TextWriter output, object analyzerLoader)
    {
        Extend(AssemblyLoadContext.Default.LoadFromAssemblyName(new AssemblyName(Compiler)), inEditor: false);
        return (int)run.Invoke(null, BindingFlags.DoNotWrapExceptions, binder: null, [arguments, paths, output, analyzerLoader], culture: null)!;
    }

    /// <summary>The runtime reports a new assembly on the thread that loads it, before that thread can use it.</summary>
    private static void ExtendWhenLoaded(bool inEditor)
    {
        lock (Lock)
        {
            if (s_compiler is not null)
            {
                Extend(s_compiler, inEditor);
                return;
            }

            if (s_isWaiting)
            {
                return;
            }

            s_isWaiting = true;
        }

        AppDomain.CurrentDomain.AssemblyLoad += (_, e) => Check(e.LoadedAssembly);
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            Check(assembly);
        }

        void Check(Assembly assembly)
        {
            if (s_compiler is null && !assembly.IsDynamic && assembly.GetName().Name == Compiler)
            {
                Extend(assembly, inEditor);
            }
        }
    }

    private static void Extend(Assembly compiler, bool inEditor)
    {
        lock (Lock)
        {
            s_compiler ??= compiler;
            if (s_compiler != compiler || AppDomain.CurrentDomain.GetData(Names.ProcessData) is "" || !Tried.Add(s_hook))
            {
                return;
            }

            try
            {
                // Into the context of the compiler, so that both use the same compiler types. Another version needs one of its own.
                AssemblyLoadContext context = AssemblyLoadContext.GetLoadContext(compiler)!;
                if (Tried.Count > 1)
                {
                    context = new UpdateContext(context);
                }

                // <package>\tools or <package>\tools\net11.0
                string tools = Path.GetDirectoryName(s_hook)!;
                tools = Path.GetFileName(tools) == "tools" ? tools : Path.GetDirectoryName(tools)!;
                string folder = Path.Combine(tools, "..", "analyzers", "dotnet", "cs");
                Assembly extension = Load("ConstGenerics.CompilerExtension");
                if (inEditor)
                {
                    Load("ConstGenerics.Editor");
                }

                extension.GetType("ConstGenerics.CompilerExtension")!.GetMethod("Apply")!.Invoke(null, [inEditor]);

                // Not from the file itself: a compiler server that is left running would keep it open.
                Assembly Load(string name) => context.LoadFromStream(new MemoryStream(File.ReadAllBytes(Path.Combine(folder, name + ".dll"))));
            }
            catch (Exception e)
            {
                Log.Write("startup hook FAILED: " + e);
            }
        }
    }

    /// <summary>For a second version of the extension: everything else is the same as for the compiler.</summary>
    private sealed class UpdateContext(AssemblyLoadContext compiler) : AssemblyLoadContext("ConstGenerics update")
    {
        protected override Assembly? Load(AssemblyName name)
        {
            // Harmony is in a resource of the extension, and found later.
            if (name.Name is null or "0Harmony" || name.Name.StartsWith("ConstGenerics.", StringComparison.Ordinal))
            {
                return null;
            }

            try
            {
                return compiler.LoadFromAssemblyName(name);
            }
            catch (FileNotFoundException)
            {
                return null;
            }
        }
    }
}
