namespace ConstGenerics;

/// <summary>Names that several projects, or several processes, have to agree on.</summary>
internal static class Names
{
    /// <summary>The package's targets define this symbol. Only code that is compiled with it can use const generics.</summary>
    public const string Symbol = "CONST_GENERICS";

    /// <summary>The namespace of the runtime library, with the types that stand for constants.</summary>
    public const string Namespace = "ConstGenerics";

    /// <summary>
    /// A file in <c>obj</c> that Visual Studio watches as a part of the project. Its compiler service changes it to make
    /// Visual Studio ask for the errors again.
    /// </summary>
    public const string RefreshFile = "ConstGenerics.refresh.txt";

    /// <summary>
    /// A file in <c>obj</c> that the design-time build depends on. Visual Studio's compiler service changes it when it
    /// closes, so that the next session runs that build again instead of using the results that it kept.
    /// </summary>
    public const string SessionFile = "ConstGenerics.session.txt";

    /// <summary>In the temporary folder: which projects each compiler service has, and which services were asked to load the extension.</summary>
    public const string TemporaryFolder = "ConstGenerics";

    /// <summary>
    /// A process whose compiler is extended has this data in its <c>AppDomain</c>: an empty text, or the reason why it failed.
    /// </summary>
    public const string ProcessData = "ConstGenerics.CompilerExtension";

    /// <summary>Make this folder in <see cref="TemporaryFolder"/> to get a log of what the extension does in each process.</summary>
    public const string LogFolder = "logs";

    /// <summary>The path of the .NET SDK's <c>csc.dll</c>, for <c>ConstGenerics.Compiler</c>.</summary>
    public const string CompilerVariable = "CONST_GENERICS_CSC";

    /// <summary>"false" makes <c>ConstGenerics.Compiler</c> compile without a compiler server.</summary>
    public const string ServerVariable = "CONST_GENERICS_SERVER";
}
