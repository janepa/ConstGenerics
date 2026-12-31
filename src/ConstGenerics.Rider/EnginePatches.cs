using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using HarmonyLib;
using JetBrains.Metadata.Reader.API;
using JetBrains.ReSharper.Feature.Services.Daemon;
using JetBrains.ReSharper.Feature.Services.CodeCompletion.Infrastructure.LookupItems;
using JetBrains.ReSharper.Feature.Services.CSharp.CodeCompletion.Infrastructure;
using JetBrains.ReSharper.Features.Intellisense.CodeCompletion.CSharp.Rules;
using JetBrains.ReSharper.Psi;
using JetBrains.Application.Settings;
using JetBrains.ReSharper.Daemon.CSharp.Stages;
using JetBrains.ReSharper.Feature.Services.CSharp.CodeStyle.Inspections;
using JetBrains.ReSharper.Feature.Services.CSharp.QuickDoc;
using JetBrains.ReSharper.Feature.Services.QuickDoc.Render;
using JetBrains.ReSharper.Psi.CodeStyle;
using JetBrains.ReSharper.Psi.CSharp;
using JetBrains.ReSharper.Psi.CSharp.CodeStyle.Suggestions;
using JetBrains.ReSharper.Psi.Tree;
using JetBrains.ReSharper.Psi.CSharp.Impl;
using JetBrains.ReSharper.Psi.CSharp.Impl.Cache2;
using JetBrains.ReSharper.Psi.CSharp.Impl.DeclaredElement;
using JetBrains.ReSharper.Psi.CSharp.Impl.Tree;
using JetBrains.ReSharper.Psi.CSharp.Parsing;
using JetBrains.ReSharper.Psi.CSharp.Gen;
using JetBrains.ReSharper.Psi.CSharp.Tree;
using JetBrains.ReSharper.Psi.ExtensionsAPI.Caches2;
using JetBrains.ReSharper.Psi.ExtensionsAPI.Resolve;
using JetBrains.ReSharper.Psi.ExtensionsAPI.Tree;
using JetBrains.ReSharper.Psi.Impl.Caches2;
using JetBrains.ReSharper.Psi.Impl.Reflection2;
using JetBrains.ReSharper.Psi.Modules;
using JetBrains.ReSharper.Psi.Parsing;
using JetBrains.ReSharper.Psi.Resolve;
using JetBrains.ReSharper.Psi.Resolve.Managed;
using JetBrains.Threading;
using JetBrains.UI.RichText;
using JetBrains.Util;

namespace ConstGenerics.Rider;

/// <summary>
/// The methods of Rider's C# engine that the plugin patches. The engine has no extension point for any of this:
/// <list type="bullet">
/// <item>how it reads <c>int Size</c> and <c>Buffer&lt;byte, 256&gt;</c> (<c>Parsing.cs</c>, <c>OutdatedFiles.cs</c>);</item>
/// <item>which type a constant stands for (<c>Arguments.cs</c>);</item>
/// <item>the constraints and the value of a parameter <c>int Size</c> (<c>Parameters.cs</c>);</item>
/// <item>calculations such as <c>Size + 1</c>, and <c>Size</c> in patterns (<c>Calculations.cs</c>, <c>Patterns.cs</c>);</item>
/// <item>types with calculations in compiled libraries (<c>CompiledTypes.cs</c>);</item>
/// <item>how it shows types and constants (<c>Display.cs</c>);</item>
/// <item>the errors and warnings it shows (<c>FalseErrors.cs</c>).</item>
/// </list>
/// All or nothing, like the compiler extension: if one of them is missing, nothing is patched.
/// <para>
/// None of them may be in a generic class: .NET compiles a method again once it has been called often, and Harmony then
/// loses the patch of a method whose code several generic types share.
/// </para>
/// </summary>
internal static partial class EnginePatches
{
    private const string HarmonyId = "ConstGenerics.Rider";
    private const BindingFlags Declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    private static readonly ILogger Logger = JetBrains.Util.Logging.Logger.GetLogger(typeof(EnginePatches));
    private static readonly Lock Lock = new();
    private static bool _attempted;

    public static bool IsApplied { get; private set; }

    public static void Apply()
    {
        lock (Lock)
        {
            if (_attempted)
            {
                return;
            }

            _attempted = true;
            var harmony = new Harmony(HarmonyId);
            try
            {
                string? missing = ApplyAll(harmony);
                IsApplied = missing is null;
                if (missing is not null)
                {
                    Logger.Error("ConstGenerics is not active: this version of Rider has no " + missing);
                }
            }
            catch (Exception e)
            {
                Logger.Error(e, "ConstGenerics is not active: Rider's C# engine could not be patched");
                harmony.UnpatchAll(HarmonyId);
            }
        }
    }

    /// <summary>Returns the name of a member that wasn't found, in which case nothing is patched.</summary>
    private static string? ApplyAll(Harmony harmony)
    {
        var plan = new List<(string Name, System.Reflection.MethodBase? Method, string Patch)>();

        // How code is read
        Add<TreeElement>(typeof(CSharpParserGenerated), "ParseTypeParameterOfTypeDeclaration", [], nameof(TypeParameterPrefix));
        Add<TreeElement>(typeof(CSharpParserGenerated), "ParseTypeParameterOfMethodDeclaration", [], nameof(MethodParameterPrefix));
        Add<TreeElement>(typeof(CSharpParserGenerated), "ParseTypeParameterOfLocalFunctionDeclaration", [], nameof(LocalFunctionParameterPrefix));
        Add<TreeElement>(typeof(CSharpParserGenerated), "ParseTypeParameterOfTypeList", [], nameof(TypeListPrefix));
        Add<TreeElement>(typeof(CSharpParserGenerated), "ParseTypeParameterOfMethodList", [], nameof(MethodListPrefix));
        Add<TreeElement>(typeof(CSharpParserGenerated), "ParseTypeParameterOfLocalFunctionList", [], nameof(LocalFunctionListPrefix));
        Add<TreeElement>(typeof(CSharpParserGenerated), "ParseTypeArgumentList", [], nameof(ArgumentListPrefix));
        Add<CSharpParser.ScanLocalFunctionFlags>(typeof(CSharpParser), "ScanLocalFunctionSignature", [typeof(bool)], nameof(LocalFunctionPrefix));
        Type[] scan = [typeof(TokenNodeType).MakeByRefType(), typeof(bool).MakeByRefType()];
        Add<CSharpParser.ScanTypeFlags>(typeof(CSharpParser), "ScanPossibleTypeArgumentList", scan, nameof(ScanArgumentsPrefix), nameof(ScanArgumentsFinalizer));
        Add<CSharpParser.ScanTypeArgumentListKind>(typeof(CSharpParser), "ScanTypeArgumentList", [typeof(CSharpParser.NameOptions)], nameof(ScanKindPostfix));
        Add<CSharpParser.ScanTypeFlags>(typeof(CSharpParser), "ScanType", [typeof(TokenNodeType).MakeByRefType(), typeof(CSharpParser.NameOptions)], nameof(ScanTypePrefix));

        Add<IReadOnlyList<IPsiSourceFile>>(typeof(ConditionalNamesCache), "UpdateDefinedInModuleAndGetTheFilesAffected", [typeof(IPsiModule)], nameof(DefinesPrefix), nameof(DefinesPostfix));
        Add<object>(typeof(ConditionalNamesCache), "MergeLoaded", [typeof(object)], nameof(LoadedPrefix));

        // Constants as type arguments
        Add<IType>(typeof(CSharpTypeFactory), "CreateType", [typeof(ITypeUsage)], nameof(TypeUsagePrefix));
        Add<ResolveResultWithInfo>(typeof(ReferenceNameStub.ReferenceNameReference), "ResolveWithoutCache", [], nameof(NamePostfix));
        Add<ResolveResultWithInfo>(typeof(ReferenceNameStub.ReferenceNameReference), "Resolve", [typeof(ISymbolTable), typeof(IAccessContext)], nameof(SimpleNamePostfix));
        Add<ISymbolTable>(typeof(ReferenceNameStub.ReferenceNameReference), "GetCompletionSymbolTable", [], nameof(CompletionPostfix));
        Add<bool>(typeof(FilterElementsInTypeArgumentsListRule), "TransformItems", [typeof(CSharpCodeCompletionContext), typeof(IItemsCollector)], nameof(KeepConstantsPrefix));
        Add<bool>(typeof(TypePreferenceItemsProvider), "TransformItems", [typeof(CSharpCodeCompletionContext), typeof(IItemsCollector)], nameof(KeepConstantsPrefix));

        // Parameters: of types, methods and local functions
        Add<IList<IType>>(typeof(TypeElement), "GetTypeParameterSuperTypes", [typeof(int)], nameof(SuperTypesPostfix));
        Add<bool>(typeof(TypeElement), "HasTypeParameterSuperTypes", [typeof(int)], nameof(HasSuperTypesPostfix));
        Add<TypeParameterConstraintFlags>(typeof(TypeElement), "GetTypeParameterConstraintFlags", [typeof(int)], nameof(FlagsPostfix));
        Add<bool>(typeof(TypeElement), "HasTypeParameterConstraintFlags", [typeof(int), typeof(TypeParameterConstraintFlags)], nameof(HasFlagsPostfix));
        foreach (Type parameter in new[] { typeof(CSharpTypeParameterOfMethod), typeof(TypeParameterOfLocalFunction) })
        {
            Add<IList<IType>>(parameter, "get_TypeConstraints", [], nameof(TypeConstraintsPostfix));
            Add<bool>(parameter, "get_HasTypeConstraints", [], nameof(HasTypeConstraintsPostfix));
            Add<bool>(parameter, "get_IsValueType", [], nameof(HasTypeConstraintsPostfix));
            Add<TypeParameterConstraintFlags>(parameter, "get_Constraints", [], nameof(ConstraintsPostfix));
        }

        // Their value: Size in an expression
        Add<IExpressionType>(typeof(ReferenceExpressionStub), "CalculateExpressionTypeAux", [typeof(IResolveContext)], nameof(ExpressionTypePostfix));
        Add<IQualifierWithTypeElement>(typeof(ReferenceExpressionStub), "AsQualifier", [typeof(IResolveContext)], nameof(QualifierPostfix));

        Add<ResolveResultWithInfo>(typeof(ReferenceExpressionReference), "PreResolve", [typeof(IResolveContext), typeof(ISymbolTable)], nameof(PreResolvePostfix));

        // Calculations and patterns: Matrix<Rows + 1, Columns>, value is Size
        Add<IType>(typeof(JetBrains.ReSharper.Psi.Impl.Resolve.SubstitutionImpl), "ApplyToDeclaredType", [typeof(IDeclaredType)], nameof(SubstitutePostfix));
        Add<ITypeParameter>(typeof(DeclaredTypeFromReflectionTypeParameter), "GetTypeElementInternal", [typeof(ReflectionTypeParameterType)], nameof(CompiledParameterPostfix));
        Add<ReflectionType>(typeof(ReflectionTypeBuilder), "CreateTypeParameterType", [typeof(IMetadataTypeParameterReferenceType)], nameof(UnknownParameterPrefix), nameof(ParameterIndexPostfix));
        Add<ReflectionType>(typeof(ReflectionTypeBuilder), "Create", [typeof(IMetadataType)], nameof(CompiledTypePrefix));
        Add<ReflectionType>(typeof(ReflectionTypeBuilder), "CreateClassType", [typeof(IMetadataClassType)], nameof(CompiledArgumentsPrefix));
        Add<ClrNameInternTrie.INode>(typeof(AssemblyDataCacheIntern), "AddTypeName", [typeof(string), typeof(string), typeof(IList<int>), typeof(IMetadataTypeInfo)], nameof(CompiledTypeNamePrefix));
        Add<string>(typeof(CompiledTypeElement), "StripTypeParametersCount", [typeof(string), typeof(int), typeof(ReflectionTypeFlags).MakeByRefType()], nameof(CompiledNamePrefix));
        AddConstructor(typeof(CompiledTypeElement), [typeof(ICompiledEntity), typeof(IReflectionBuilder), typeof(CompiledTypeElementFactory), typeof(IMetadataTypeInfo)], nameof(CompiledTypeConstructorPostfix));
        AddConstructor(typeof(JetBrains.ReSharper.Psi.Impl.reflection2.elements.Compiled.Method), [typeof(CompiledTypeElement), typeof(IReflectionBuilder), typeof(IMetadataMethod), typeof(bool), typeof(CompiledTypeElementFactory)], nameof(CompiledMethodConstructorPostfix));
        Add<ConstantOrTypePatternKind>(typeof(ConstantOrTypePattern), "GetKind", [typeof(IResolveContext), typeof(bool?)], nameof(PatternKindPrefix));
        Add<IType>(typeof(ConstantOrTypePattern), "GetPatternType", [typeof(IResolveContext)], nameof(PatternTypePrefix));

        // Inspections that expect a name in each type
        Add<IBuiltInTypeReferenceStyleSuggestion>(typeof(BuiltInTypeReferenceStyleInspector), "TrySuggest", [typeof(ITreeNode), typeof(IContextBoundSettingsStore), typeof(IEnumerable<ICodeStyleAdviser>)], nameof(StylePrefix));
        Add<bool>(typeof(PreUnsafeEvolutionUnsafeContextCheckingStageProcess), "VisitUserTypeUsage", [typeof(IUserTypeUsage), typeof(IHighlightingConsumer)], nameof(UnsafePrefix));
        Add<object>(typeof(AliasDirectiveCache.InfoBuilder), "PutReferenceName", [typeof(IReferenceName)], nameof(AliasPrefix));

        // What Rider shows
        Add<bool>(typeof(CSharpTypePresenter), "BuildDeclaredTypePresentableName", [typeof(IDeclaredType), typeof(RichText), typeof(TypePresentationStyle)], nameof(PresentPrefix));
        Add<bool>(typeof(CSharpHtmlTypePresenter), "BuildDeclaredTypePresentableName", [typeof(IDeclaredType), typeof(RichText), typeof(TypePresentationStyle), typeof(ElementLinkCollector)], nameof(PresentHtmlPrefix));
        Add<RichText>(typeof(CSharpDeclaredElementPresenter), "GetTypeParametersRichText", [typeof(DeclaredElementPresenterStyle), typeof(IList<ITypeParameter>), typeof(ISubstitution), typeof(int), typeof(TextRange[]).MakeByRefType()], nameof(TypeParametersPostfix));

        // Not in the assemblies of InspectCode, which releases are built with
        if (Type.GetType("JetBrains.Rider.Backend.Features.QuickDoc.CSharp.GenericConstraintHelpers, Rider.Backend") is { } constraints)
        {
            Add<bool>(constraints, "HasConstraints", [typeof(ITypeParameter)], nameof(HasConstraintsPostfix));
        }

        Add<bool>(typeof(DefaultHighlightingConsumer), "ConsumeHighlighting", [typeof(HighlightingInfo)], nameof(ConsumePrefix));

        foreach (var step in plan)
        {
            if (step.Method is null)
            {
                return step.Name;
            }
        }

        foreach (var step in plan)
        {
            var patch = new HarmonyMethod(typeof(EnginePatches).GetMethod(step.Patch, Declared));
            try
            {
                harmony.Patch(
                    step.Method,
                    prefix: step.Patch.EndsWith("Prefix", StringComparison.Ordinal) ? patch : null,
                    postfix: step.Patch.EndsWith("Postfix", StringComparison.Ordinal) ? patch : null,
                    finalizer: step.Patch.EndsWith("Finalizer", StringComparison.Ordinal) ? patch : null);
            }
            catch (Exception e)
            {
                throw new InvalidOperationException($"{step.Patch} can't change {step.Name}: {e.Message}", e);
            }
        }

        return null;

        void AddConstructor(Type type, Type[] parameters, string patch) => plan.Add(($"{type.Name}..ctor", type.GetConstructor(Declared, parameters), patch));

        void Add<TReturn>(Type type, string method, Type[] parameters, params string[] patches)
        {
            MethodInfo? found = type.GetMethod(method, Declared, parameters);
            foreach (string patch in patches)
            {
                plan.Add(($"{type.Name}.{method}", found is not null && (found.ReturnType == typeof(TReturn) || found.ReturnType == typeof(void)) ? found : null, patch));
            }
        }
    }

    /// <summary>A mistake in a patch must not take Rider's own result away. Rider stops its work with an exception too, which has to go through.</summary>
    private static bool IsSwallowed(Exception exception)
    {
        if (exception.IsOperationCanceled())
        {
            return false;
        }

        Logger.Error(exception);
        return true;
    }
}
