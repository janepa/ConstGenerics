using System;

namespace ConstGenerics;

/// <summary>
/// Extends the C# compiler in this process with const generics. The compiler has no extension point for this, so internal
/// methods are patched (Harmony).
/// </summary>
/// <remarks>
/// The patches are there for the whole process, and an editor has many projects in one. So they only change code that is
/// parsed with the symbol <see cref="Names.Symbol"/>, which the package's targets define. Without the package, the code is
/// ordinary C# again. It's all or nothing: if anything the patches need is missing from the compiler, nothing is patched,
/// and error CG0001 says what is missing.
/// </remarks>
public static class CompilerExtension
{
    private static readonly Attempts Attempts = new(Names.ProcessData);
    private static readonly Guid Build = typeof(CompilerExtension).Assembly.ManifestModule.ModuleVersionId;
    private static readonly object Lock = new();
    private static bool _attempted;

    /// <summary>Whether this process belongs to an editor, whose compiler has parsed files and compiled methods before.</summary>
    internal static bool InEditor { get; private set; }

    /// <summary>Why the compiler could not be extended, or null.</summary>
    public static string? FailureReason { get; private set; }

    /// <summary>The same for the whole process: another copy of this assembly may have extended the compiler.</summary>
    internal static string? FindFailure() => Attempts.Failure;

    /// <summary>The first unexpected exception in a patch. The tests check that there is none.</summary>
    internal static Exception? SwallowedException { get; private set; }

    /// <summary>Extends the compiler. Safe to call any number of times, from any thread.</summary>
    /// <returns><see cref="FailureReason"/>.</returns>
    public static string? Apply(bool inEditor)
    {
        lock (Lock)
        {
            if (_attempted)
            {
                return FailureReason;
            }

            _attempted = true;
            if (!Attempts.Start(Build))
            {
                FailureReason = Attempts.Failure;
                Log.Write("another copy " + (FailureReason is null ? "has extended the compiler" : "has failed"));
                return FailureReason;
            }

            InEditor = inEditor;
            HarmonyLoader.Register();
            IEditorSupport? editor = inEditor ? EditorSupport.Find() : null;
            try
            {
                editor?.BeforePatching();
                Patches.Apply();
                Log.Write("compiler extended");
            }
            catch (Exception e)
            {
                FailureReason = e is MissingMemberException ? e.Message : $"{e.GetType().Name}: {e.Message}";
                Attempts.Fail(Build, FailureReason);
                Log.Write("FAILED: " + e);
            }

            editor?.AfterPatching(succeeded: FailureReason is null);
            return FailureReason;
        }
    }

    /// <summary>
    /// For the <c>catch</c> of a patch. It accepts every exception, because the compiler has to go on, with C#'s own rules.
    /// Without this, a bug in a patch would only show as one of C#'s errors.
    /// </summary>
    internal static bool IsSwallowed(Exception exception)
    {
        if (exception is OperationCanceledException)
        {
            return false;
        }

        if (SwallowedException is null)
        {
            SwallowedException = exception;
            Log.Write("ERROR in a patch: " + exception);
        }

        return true;
    }
}
