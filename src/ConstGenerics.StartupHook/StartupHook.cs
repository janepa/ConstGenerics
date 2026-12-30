using System;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;
using ConstGenerics;

/// <summary>
/// Extends the compiler with <c>ConstGenerics.CompilerExtension</c>. The .NET runtime calls <see cref="Initialize"/>:
/// <list type="bullet">
/// <item>when the compiler (csc) or its server (VBCSCompiler) starts, because of the variable <c>DOTNET_STARTUP_HOOKS</c>;</item>
/// <item>in the compiler service of an editor, which is running already, because <c>ConstGenerics.BuildTasks</c> asks the runtime to.</item>
/// </list>
/// </summary>
/// <remarks>.NET prescribes the name of this class and of its method, and that it has no namespace.</remarks>
internal static class StartupHook
{
    private const string Compiler = "Microsoft.CodeAnalysis.CSharp";

    private static readonly object Lock = new();
    private static bool s_isDone;

    public static void Initialize()
    {
        Log.Write("startup hook in " + Environment.GetCommandLineArgs()[0]);
        try
        {
            switch (Path.GetFileNameWithoutExtension(Environment.GetCommandLineArgs()[0]))
            {
                case "VBCSCompiler":
                    // It can start several compilations at once, so the compiler has to be extended before the first.
                    Extend(AssemblyLoadContext.Default.LoadFromAssemblyName(new AssemblyName(Compiler)), inEditor: false);
                    break;
                case "csc":
                    // It usually passes its work on to the server, and doesn't load the compiler at all.
                    ExtendWhenLoaded(inEditor: false);
                    break;
                default:
                    ExtendWhenLoaded(inEditor: true);
                    break;
            }
        }
        catch (Exception e)
        {
            Log.Write("startup hook FAILED: " + e); // the analyzer reports CG0001
        }
    }

    /// <summary>The runtime reports a new assembly on the thread that loads it, before that thread can use it.</summary>
    private static void ExtendWhenLoaded(bool inEditor)
    {
        AppDomain.CurrentDomain.AssemblyLoad += (_, e) => Check(e.LoadedAssembly);
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            Check(assembly);
        }

        void Check(Assembly assembly)
        {
            if (!s_isDone && !assembly.IsDynamic && assembly.GetName().Name == Compiler)
            {
                Extend(assembly, inEditor);
            }
        }
    }

    private static void Extend(Assembly compiler, bool inEditor)
    {
        lock (Lock)
        {
            if (s_isDone)
            {
                return;
            }

            s_isDone = true;
            try
            {
                // Into the context of the compiler, so that both use the same compiler types.
                AssemblyLoadContext context = AssemblyLoadContext.GetLoadContext(compiler)!;
                string folder = Path.Combine(Path.GetDirectoryName(typeof(StartupHook).Assembly.Location)!, "..", "analyzers", "dotnet", "cs");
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
}
