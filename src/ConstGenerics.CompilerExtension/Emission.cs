using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeGen;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.CodeGen;
using Microsoft.CodeAnalysis.CSharp.Emit;
using Microsoft.CodeAnalysis.CSharp.Symbols;
using Microsoft.CodeAnalysis.Emit;
using Microsoft.CodeAnalysis.PooledObjects;

namespace ConstGenerics;

// The compiled code of methods with calculated constants: see HiddenMethod and Signatures. Only a build needs this.
internal static partial class Emission
{
    public static IEnumerable<Patches.Patch> GetPatches() =>
    [
        .. GetExtraParameterPatches(),
        new(typeof(MethodCompiler), nameof(MethodCompiler.LowerBodyOrInitializer), prefix: nameof(CompileBody), from: typeof(Emission)),
        new(typeof(MethodCompiler), nameof(MethodCompiler.CompileNamedType), transpiler: nameof(AcceptUnknownConstants), from: typeof(Emission)),
        new(typeof(TypeCompilationState), nameof(TypeCompilationState.AddSynthesizedMethod), prefix: nameof(CompileAddedMethod), from: typeof(Emission)),
        new(typeof(MethodCompiler), nameof(MethodCompiler.GenerateMethodBody), prefix: nameof(ConvertStructs), from: typeof(Emission)),
        new(typeof(CodeGenerator), nameof(CodeGenerator.EmitCallExpression), prefix: nameof(EmitCall), from: typeof(Emission)),
        new(typeof(Microsoft.Cci.MetadataWriter), nameof(Microsoft.Cci.MetadataWriter.GetStandaloneSignatureHandle), prefix: nameof(WriteInstanceCall), from: typeof(Emission)),
        new(typeof(CodeGenerator), nameof(CodeGenerator.ShouldUseIndirectReturn), prefix: nameof(ReturnDirectly), from: typeof(Emission)),
        new(typeof(MethodSymbol), "Microsoft.Cci.ISignature.GetType", postfix: nameof(WriteReturnType), from: typeof(Emission)),
        new(typeof(ParameterSymbol), "Microsoft.Cci.IParameterTypeInformation.GetType", postfix: nameof(WriteParameterType), from: typeof(Emission)),
        new(typeof(ParameterTypeInformation), "Microsoft.Cci.IParameterTypeInformation.GetType", postfix: nameof(WriteOtherParameterType), from: typeof(Emission)),
        new(typeof(PropertySymbol), "Microsoft.Cci.ISignature.GetType", postfix: nameof(WritePropertyType), from: typeof(Emission)),
        new(typeof(FieldSymbol), "Microsoft.Cci.IFieldReference.GetType", postfix: nameof(WriteFieldType), from: typeof(Emission)),
        new(typeof(FieldSymbol), nameof(FieldSymbol.GetMetadataConstantValue), prefix: nameof(WriteFieldValue), from: typeof(Emission)),
        new(typeof(MemberSignatureComparer), nameof(MemberSignatureComparer.Equals), postfix: nameof(CompareWithInterface), overload: m => m.GetParameters().Length == 2, from: typeof(Emission)),
    ];

    /// <summary>For each type that is being compiled, how many hidden methods it has.</summary>
    private static readonly ConditionalWeakTable<TypeCompilationState, StrongBox<int>> Counts = new();

    // ---- The code

    /// <summary>
    /// What <c>MethodCompiler.LowerBodyOrInitializer</c> does, with the code in a hidden method. C# compiles hidden methods later,
    /// as it does with those that it adds itself.
    /// </summary>
    private static bool CompileBody(
        MethodSymbol method, SourceExtensionImplementationMethodSymbol? extensionImplementationMethod, int methodOrdinal, BoundStatement body,
        SynthesizedSubmissionFields previousSubmissionFields, TypeCompilationState compilationState, MethodInstrumentation instrumentation,
        DebugDocumentProvider debugDocumentProvider, ref ImmutableArray<SourceSpan> codeCoverageSpans, BindingDiagnosticBag diagnostics,
        ref VariableSlotAllocator? lazyVariableSlotAllocator, ArrayBuilder<EncLambdaInfo> lambdaDebugInfoBuilder,
        ArrayBuilder<LambdaRuntimeRudeEditInfo> lambdaRuntimeRudeEditsBuilder, ArrayBuilder<EncClosureInfo> closureDebugInfoBuilder,
        ref StateMachineTypeSymbol? stateMachineTypeOpt, ref BoundStatement __result)
    {
        if (!Calculations.Exist || body.HasErrors || !compilationState.Emitting || !NeedsHiddenMethod(method, body))
        {
            return true;
        }

        stateMachineTypeOpt = null;
        BoundStatement code = LocalRewriter.Rewrite(
            method.DeclaringCompilation, method, methodOrdinal, method.ContainingType, body, compilationState, previousSubmissionFields,
            allowOmissionOfConditionalCalls: true, instrumentation, debugDocumentProvider, diagnostics,
            out codeCoverageSpans, out bool hasLambdas, out bool hasLocalFunctions, out bool hasAwaitInHandler);
        __result = code;
        if (code.HasErrors)
        {
            return false;
        }

        if (extensionImplementationMethod is not null)
        {
            code = (BoundStatement)new ExtensionMethodBodyRewriter(method, extensionImplementationMethod).Visit(code);
            method = extensionImplementationMethod;
        }
        else
        {
            code = ExtensionMethodReferenceRewriter.Rewrite(code);
        }

        if (hasAwaitInHandler)
        {
            code = AsyncExceptionHandlerRewriter.Rewrite(method, method.ContainingType, code, compilationState, diagnostics);
        }

        lazyVariableSlotAllocator ??= compilationState.ModuleBuilderOpt!.TryCreateVariableSlotAllocator(method, method, diagnostics.DiagnosticBag);
        HiddenMethod hidden = MakeHiddenMethod(method, compilationState);
        code = BodyMover.Move(code, hidden);
        if (!code.HasErrors && (hasLambdas || hasLocalFunctions) && !Report(hidden, body.Syntax, diagnostics))
        {
            code = ClosureConversion.Rewrite(
                code, hidden.ContainingType, hidden.ThisParameter, hidden, methodOrdinal, null!, lambdaDebugInfoBuilder, lambdaRuntimeRudeEditsBuilder,
                closureDebugInfoBuilder, lazyVariableSlotAllocator, compilationState, diagnostics, null!);
        }

        // The initializers of the fields are compiled on their own. The code of the constructor comes after them.
        __result = Finish(method, hidden, code, compilationState, diagnostics, continues: method.MethodKind is MethodKind.Constructor or MethodKind.StaticConstructor && body is not BoundBlock);
        return false;
    }

    /// <summary>For the methods that C# adds itself, such as <c>Equals</c> of a record.</summary>
    private static void CompileAddedMethod(TypeCompilationState __instance, MethodSymbol method, ref BoundStatement body)
    {
        if (!Calculations.Exist || method is HiddenMethod || body.HasErrors || !__instance.Emitting || !NeedsHiddenMethod(method, body))
        {
            return;
        }

        HiddenMethod hidden = MakeHiddenMethod(method, __instance);
        BoundStatement code = BodyMover.Move(body, hidden);
        body = Finish(method, hidden, code, __instance, diagnostics: null);
    }

    private static HiddenMethod MakeHiddenMethod(MethodSymbol method, TypeCompilationState state, HiddenMethod? target = null) =>
        Completed.Create<HiddenMethod>(Constants.FindLibrary(state.Compilation)!, method, ++Counts.GetValue(state, _ => new StrongBox<int>()).Value, target);

    private static bool Report(HiddenMethod method, SyntaxNode syntax, BindingDiagnosticBag? diagnostics)
    {
        string? error = method.Error ?? (method.ContainingType.IsRefLikeType ? $"The members of a ref struct, such as '{method.ContainingType.Name}', can't use calculated constants" : null);
        if (error is null)
        {
            return false;
        }

        diagnostics?.DiagnosticBag?.Add(Diagnostic.Create(Diagnostics.Unsupported, syntax.Location, error));
        return true;
    }

    /// <summary>Adds the hidden method, and returns the code of the original one: a call to it.</summary>
    /// <param name="continues">Whether the original one has more code after this.</param>
    private static BoundStatement Finish(MethodSymbol method, HiddenMethod hidden, BoundStatement code, TypeCompilationState state, BindingDiagnosticBag? diagnostics, bool continues = false)
    {
        SyntaxNode syntax = code.Syntax;
        if (code.HasErrors || Report(hidden, syntax, diagnostics))
        {
            return code;
        }

        Add(hidden, continues ? new BoundStatementList(syntax, [code, new BoundReturnStatement(syntax, RefKind.None, null, @checked: false)]) : code);

        // The type of a struct isn't known to the original method. So another hidden method takes it out of an object.
        if (HasBoxedSignature(method))
        {
            HiddenMethod unboxing = MakeHiddenMethod(method, state, hidden);
            Add(unboxing, MakeCall(syntax, unboxing, hidden.Construct([.. unboxing.TypeParameters.Select(p => TypeWithAnnotations.Create(p))])));
            hidden = unboxing;
        }

        return MakeCall(syntax, method, hidden.Construct(), continues);

        void Add(HiddenMethod added, BoundStatement body)
        {
            state.ModuleBuilderOpt!.AddSynthesizedDefinition(added.ContainingType, added.GetCciAdapter());
            state.AddSynthesizedMethod(added, body);
        }
    }

    /// <summary><c>{ return target(parameters); }</c></summary>
    private static BoundStatement MakeCall(SyntaxNode syntax, MethodSymbol caller, MethodSymbol target, bool continues = false)
    {
        ImmutableArray<ParameterSymbol> parameters = caller.Parameters;
        ImmutableArray<RefKind> kinds = parameters.Any(p => p.RefKind != RefKind.None) ? [.. parameters.Select(p => p.RefKind == RefKind.RefReadOnlyParameter ? RefKind.In : p.RefKind)] : default;
        BoundExpression? receiver = caller.IsStatic ? null : BoundNodes.Make<BoundThisReference>(syntax, caller.ContainingType);
        BoundExpression call = BoundNodes.Call(
            syntax, receiver, target, [.. parameters.Select(p => (BoundExpression)BoundNodes.Make<BoundParameter>(syntax, p, p.Type))], kinds);
        if (continues)
        {
            return new BoundStatementList(syntax, [new BoundExpressionStatement(syntax, call)]);
        }

        ImmutableArray<BoundStatement> statements = caller.ReturnsVoid
            ? [new BoundExpressionStatement(syntax, call), new BoundReturnStatement(syntax, RefKind.None, null, @checked: false)]
            : [new BoundReturnStatement(syntax, caller.RefKind, call, @checked: false)];
        return new BoundBlock(syntax, ImmutableArray<LocalSymbol>.Empty, statements);
    }

    // ---- The instructions

    /// <summary>The call from the original method to the hidden one, whose address the runtime library finds.</summary>
    private static bool EmitCall(CodeGenerator __instance, BoundCall call, CodeGenerator.UseKind useKind)
    {
        if (call.Method.OriginalDefinition is not HiddenMethod hidden || __instance._method is HiddenMethod)
        {
            return true;
        }

        CSharpCompilation compilation = __instance._module.Compilation;
        AssemblySymbol library = Constants.FindLibrary(compilation)!;
        TypeSymbol list = Constants.Find(library, "NoArguments");
        foreach (TypeWithAnnotations argument in call.Method.TypeArgumentsWithAnnotations.Reverse())
        {
            list = Constants.Make(library, "Arguments", argument.Type, list);
        }

        NamedTypeSymbol method = Constants.Make(library, "Method", hidden.ContainingType, Constants.Encode(library, hidden.Number), list);
        FunctionPointerTypeSymbol signature = FunctionPointerTypeSymbol.CreateFromParts(
            hidden.IsStatic ? Microsoft.Cci.CallingConvention.Default : Microsoft.Cci.CallingConvention.HasThis,
            callingConventionModifiers: default, Erase(call.Method.ReturnTypeWithAnnotations, GetReturnInModifier(hidden)), ByReference(call.Method.RefKind),
            [.. call.Method.Parameters.Select(p => Erase(p.TypeWithAnnotations, GetParameterInModifier(hidden.Parameters[p.Ordinal])))], [.. call.Method.Parameters.Select(p => ByReference(p.RefKind))], compilation);

        ILBuilder builder = __instance._builder;
        int count = call.Arguments.Length + 1;
        if (!hidden.IsStatic)
        {
            builder.EmitOpCode(ILOpCode.Ldarg_0);
            count++;
        }

        __instance.EmitArguments(call.Arguments, call.Method.Parameters, call.ArgumentRefKindsOpt);
        builder.EmitOpCode(ILOpCode.Ldsfld);
        __instance.EmitSymbolToken((FieldSymbol)method.GetMembers("Pointer").Single(), call.Syntax);
        builder.EmitOpCode(ILOpCode.Calli, (hidden.ReturnsVoid ? 0 : 1) - count);
        __instance.EmitSignatureToken(signature, call.Syntax);
        __instance.EmitCallCleanup(call.Syntax, useKind, signature.Signature);
        return false;

        TypeWithAnnotations Erase(TypeWithAnnotations type, TypeSymbol? inModifier) => inModifier is not null || Calculations.IsIn(type.Type) ? TypeWithAnnotations.Create(compilation.GetSpecialType(SpecialType.System_Object)) : type;

        static RefKind ByReference(RefKind kind) => kind == RefKind.None ? kind : RefKind.Ref;
    }

    /// <summary>C# has no function pointers to instance methods, so it would leave out that there is a <c>this</c>.</summary>
    private static bool WriteInstanceCall(Microsoft.Cci.MetadataWriter __instance, Microsoft.Cci.ISignature signature, ref EntityHandle __result)
    {
        if ((signature.CallingConvention & Microsoft.Cci.CallingConvention.HasThis) == 0)
        {
            return true;
        }

        var builder = new BlobBuilder();
        MethodSignatureEncoder encoder = new BlobEncoder(builder).MethodSignature(SignatureCallingConvention.Default, genericParameterCount: 0, isInstanceMethod: true);
        __instance.SerializeReturnValueAndParameters(encoder, signature, ImmutableArray<Microsoft.Cci.IParameterTypeInformation>.Empty);
        __result = __instance.GetOrAddStandaloneSignatureHandle(__instance.metadata.GetOrAddBlob(builder));
        return false;
    }

    /// <summary>In a debug build, C# puts the result into a local variable first. Its type isn't known here.</summary>
    private static bool ReturnDirectly(CodeGenerator __instance, ref bool __result)
    {
        if (__instance._method is HiddenMethod || Signatures.FindForReturn(__instance._method) is null && !Calculations.IsIn(__instance._method.ReturnType))
        {
            return true;
        }

        __result = false;
        return false;
    }

    /// <summary>Converts structs with calculated constants from and to <c>object</c>, wherever a method with these in its signature is called.</summary>
    private static void ConvertStructs(PEModuleBuilder moduleBuilder, MethodSymbol method, ref BoundStatement block, BindingDiagnosticBag diagnostics)
    {
        if (Calculations.Exist)
        {
            block = (BoundStatement)new StructConverter(moduleBuilder.Compilation, method, diagnostics).Visit(block)!;
        }
    }

    // ---- The signatures

    private static void WriteReturnType(MethodSymbol __instance, EmitContext context, ref Microsoft.Cci.ITypeReference __result)
    {
        if (GetReturnInModifier(__instance) is { } real)
        {
            __result = Signatures.Write(context, real);
        }
    }

    private static TypeSymbol? GetReturnInModifier(MethodSymbol method) => method is HiddenMethod { Target: not null } unboxing
        ? unboxing.UnderlyingMethod.RefKind == RefKind.None && Signatures.FindForReturn(unboxing.UnderlyingMethod) is not null ? unboxing.ReturnType : null
        : Signatures.FindForReturn(method);

    private static void WriteParameterType(ParameterSymbol __instance, EmitContext context, ref Microsoft.Cci.ITypeReference __result)
    {
        if (GetParameterInModifier(__instance) is { } real)
        {
            __result = Signatures.Write(context, real);
        }
    }

    private static TypeSymbol? GetParameterInModifier(ParameterSymbol parameter) => parameter.ContainingSymbol is HiddenMethod { Target: not null } unboxing
        ? parameter.RefKind == RefKind.None && Signatures.FindForParameter(unboxing.UnderlyingMethod.Parameters[parameter.Ordinal]) is not null ? parameter.Type : null
        : Signatures.FindForParameter(parameter);

    /// <summary>The parameters of a method in a generic type or another project.</summary>
    private static void WriteOtherParameterType(ParameterTypeInformation __instance, EmitContext context, ref Microsoft.Cci.ITypeReference __result) =>
        WriteParameterType(__instance._underlyingParameter, context, ref __result);

    private static void WritePropertyType(PropertySymbol __instance, EmitContext context, ref Microsoft.Cci.ITypeReference __result)
    {
        if (Signatures.FindForProperty(__instance) is { } real)
        {
            __result = Signatures.Write(context, real);
        }
    }

    private static void WriteFieldType(FieldSymbol __instance, EmitContext context, ref Microsoft.Cci.ITypeReference __result)
    {
        if (Calculations.Exist && Signatures.FindForField(__instance) is { } real)
        {
            // The type of a const stays. For a compiler that doesn't know about these, it has no value.
            __result = __instance.IsConst ? Signatures.Write(context, real, __result, isRequired: true) : Signatures.Write(context, real);
        }
    }

    /// <summary>C# checks that each <c>const</c> has a value before it compiles anything.</summary>
    private static IEnumerable<CodeInstruction> AcceptUnknownConstants(IEnumerable<CodeInstruction> instructions)
    {
        MethodInfo getValue = typeof(FieldSymbol).GetMethod(nameof(FieldSymbol.GetConstantValue), Patches.All)!;
        MethodInfo check = typeof(Emission).GetMethod(nameof(GetValueOrPlaceholder), Patches.All)!;
        bool isFound = false;
        foreach (CodeInstruction instruction in instructions)
        {
            if (instruction.Calls(getValue))
            {
                (instruction.opcode, instruction.operand, isFound) = (System.Reflection.Emit.OpCodes.Call, check, true);
            }

            yield return instruction;
        }

        if (!isFound)
        {
            throw new MissingMethodException("it doesn't check the values of constants where this is expected");
        }
    }

    private static ConstantValue? GetValueOrPlaceholder(FieldSymbol field, ConstantFieldsInProgress inProgress, bool earlyDecodingWellKnownAttributes) =>
        field.GetConstantValue(inProgress, earlyDecodingWellKnownAttributes) ?? (Patches.FindUnknownConstant(field) is null ? null : ConstantValue.Null);

    /// <summary>.NET wants a value for each <c>const</c>. Nobody reads this one.</summary>
    private static bool WriteFieldValue(FieldSymbol __instance, EmitContext context, ref MetadataConstant? __result)
    {
        if (!__instance.IsConst || Patches.FindUnknownConstant(__instance.OriginalDefinition) is null)
        {
            return true;
        }

        TypeCode code = Constants.CodeOf(__instance.Type);
        __result = ((PEModuleBuilder)context.Module).CreateConstant(
            __instance.Type, code == TypeCode.String ? null : Values.Zero(code), (CSharpSyntaxNode?)context.SyntaxNode, context.Diagnostics);
        return false;
    }

    /// <summary>
    /// <c>class Six : IGrow&lt;5&gt; { public Matrix&lt;6&gt; Grow() }</c>: to .NET, the interface has another signature. As in other such cases,
    /// C# adds a method that calls this one.
    /// </summary>
    private static void CompareWithInterface(MemberSignatureComparer __instance, Symbol member1, Symbol member2, ref bool __result)
    {
        if (__result && member1 is MethodSymbol implementation && member2 is MethodSymbol interfaceMethod
            && (ReferenceEquals(__instance, MemberSignatureComparer.RuntimeImplicitImplementationComparer) || ReferenceEquals(__instance, MemberSignatureComparer.RuntimeExplicitImplementationSignatureComparer)))
        {
            __result = Signatures.AreSame(implementation, interfaceMethod) && ExtraParameters.AreSame(implementation, interfaceMethod);
        }
    }

    // ---- Which methods

    /// <summary>Whether the code uses a type with a calculated constant.</summary>
    private static bool NeedsHiddenMethod(MethodSymbol method, BoundStatement body)
    {
        // Matrix<Rows + 1> Next { get; } only copies a reference
        if (method is SourcePropertyAccessorSymbol { IsAutoPropertyAccessor: true })
        {
            return false;
        }

        // A struct is an object in the signature, and only hidden methods convert it.
        if (HasBoxedSignature(method))
        {
            return true;
        }

        var finder = new CalculationFinder();
        finder.Visit(body);
        return finder.Found;
    }

    private static bool HasBoxedSignature(MethodSymbol method) =>
        Signatures.IsBoxed(Signatures.FindForReturn(method), method.RefKind) || method.Parameters.Any(p => Signatures.IsBoxed(Signatures.FindForParameter(p), p.RefKind));

    private sealed class CalculationFinder : BoundTreeWalkerWithStackGuardWithoutRecursionOnTheLeftOfBinaryOperator
    {
        public bool Found { get; private set; }

        public override BoundNode? Visit(BoundNode? node)
        {
            if (Found || node is null)
            {
                return null;
            }

            Found = node is BoundExpression { Type: { } type } && Calculations.IsIn(type) || node switch
            {
                BoundCall call => IsIn(call.Method),
                BoundLocal local => Calculations.IsIn(local.LocalSymbol.Type),
                BoundMethodGroup group => group.TypeArgumentsOpt is { IsDefault: false } arguments && arguments.Any(a => Calculations.IsIn(a.Type)),
                BoundDelegateCreationExpression { MethodOpt: { } target } => IsIn(target),
                BoundConversion { Conversion.Method: { } conversion } => IsIn(conversion),
                BoundFieldAccess field => Calculations.IsIn(field.FieldSymbol.ContainingType),
                BoundPropertyAccess property => Calculations.IsIn(property.PropertySymbol.ContainingType),
                BoundTypePattern pattern => Calculations.IsIn(pattern.DeclaredType.Type),
                BoundLocalDeclaration declaration => Calculations.IsIn(declaration.LocalSymbol.Type),
                BoundPattern pattern => Calculations.IsIn(pattern.NarrowedType) || Calculations.IsIn(pattern.InputType),
                BoundLocalFunctionStatement function => IsInSignature(function.Symbol),
                BoundLambda lambda => IsInSignature(lambda.Symbol),
                BoundCatchBlock { ExceptionTypeOpt: { } exception } => Calculations.IsIn(exception),
                _ => false,
            };
            return Found ? null : base.Visit(node);
        }

        private static bool IsInSignature(MethodSymbol method) =>
            Calculations.IsIn(method.ReturnType) || method.Parameters.Any(p => Calculations.IsIn(p.Type)) || method.TypeParameters.Any(p => p.ConstraintTypesNoUseSiteDiagnostics.Any(c => Calculations.IsIn(c.Type)));

        private static bool IsIn(MethodSymbol method)
        {
            // An extension member is compiled as a static method of the class around it.
            if (method.IsExtensionBlockMember() && method.OriginalDefinition.TryGetCorrespondingExtensionImplementationMethod() is { } implementation)
            {
                method = implementation.AsMember(method.ContainingType.ContainingType).ConstructIfGeneric(method.ContainingType.TypeArgumentsWithAnnotationsNoUseSiteDiagnostics.Concat(method.TypeArgumentsWithAnnotations));
            }

            return Calculations.IsIn(method.ContainingType) || method.Arity > 0 && (method.TypeArgumentsWithAnnotations.Any(a => Calculations.IsIn(a.Type)) || ExtraParameters.HasUnknown(method));
        }
    }

    private sealed class StructConverter(CSharpCompilation compilation, MethodSymbol method, BindingDiagnosticBag diagnostics) : BoundTreeRewriterWithStackGuardWithoutRecursionOnTheLeftOfBinaryOperator
    {
        private TypeSymbol Object => compilation.GetSpecialType(SpecialType.System_Object);

        public override BoundNode? VisitCall(BoundCall node)
        {
            var call = (BoundCall)base.VisitCall(node)!;
            if (call.Method.OriginalDefinition is HiddenMethod && method is not HiddenMethod { Target: not null })
            {
                return call;
            }

            if (Box(call.Method, call.Arguments) is { } arguments)
            {
                call = call.Update(
                    call.ReceiverOpt, call.InitialBindingReceiverIsSubjectToCloning, call.Method, arguments, call.ArgumentNamesOpt, call.ArgumentRefKindsOpt, call.IsDelegateCall,
                    call.Expanded, call.InvokedAsExtensionMethod, call.ArgsToParamsOpt, call.DefaultArguments, call.ResultKind, call.OriginalMethodsOpt, call.Type);
            }

            return !call.Method.ReturnsVoid && Signatures.IsBoxed(Signatures.FindForReturn(call.Method), call.Method.RefKind) ? Unbox(call) : call;
        }

        public override BoundNode? VisitObjectCreationExpression(BoundObjectCreationExpression node)
        {
            var creation = (BoundObjectCreationExpression)base.VisitObjectCreationExpression(node)!;
            return Box(creation.Constructor, creation.Arguments) is { } arguments
                ? creation.Update(
                    creation.Constructor, creation.ConstructorsGroup, arguments, creation.ArgumentNamesOpt, creation.ArgumentRefKindsOpt, creation.Expanded, creation.ArgsToParamsOpt,
                    creation.DefaultArguments, creation.ConstantValueOpt, creation.InitializerExpressionOpt, creation.WasTargetTyped, creation.Type)
                : creation;
        }

        public override BoundNode? VisitDelegateCreationExpression(BoundDelegateCreationExpression node)
        {
            if (node.MethodOpt is { } target && IsAnyBoxed(target) || node.Type.DelegateInvokeMethod() is { } invoke && IsAnyBoxed(invoke))
            {
                diagnostics.DiagnosticBag?.Add(Diagnostic.Create(
                    Diagnostics.Unsupported, node.Syntax.Location, "A delegate can't have a method with a struct with a calculated constant in its signature. Use a lambda expression that calls it, or a class"));
            }

            return base.VisitDelegateCreationExpression(node);

            static bool IsAnyBoxed(MethodSymbol method) =>
                !method.ReturnsVoid && Signatures.IsBoxed(Signatures.FindForReturn(method), method.RefKind) || method.Parameters.Any(p => Signatures.IsBoxed(Signatures.FindForParameter(p.OriginalDefinition), p.RefKind));
        }

        /// <summary>In the hidden method that converts them: its parameters are objects.</summary>
        public override BoundNode? VisitParameter(BoundParameter node) =>
            method is HiddenMethod { Target: not null } && node.ParameterSymbol.RefKind == RefKind.None && !node.Type.IsReferenceType
            && Signatures.FindForParameter(((HiddenMethod)method).UnderlyingMethod.Parameters[node.ParameterSymbol.Ordinal]) is not null
                ? Convert(node.Update(node.ParameterSymbol, Object), node.Type, Conversion.Unboxing)
                : node;

        public override BoundNode? VisitReturnStatement(BoundReturnStatement node)
        {
            var result = (BoundReturnStatement)base.VisitReturnStatement(node)!;
            return method is HiddenMethod { Target: not null, RefKind: RefKind.None } hidden && result.ExpressionOpt is { Type.IsReferenceType: false } value && Signatures.FindForReturn(hidden.UnderlyingMethod) is not null
                ? result.Update(result.RefKind, Convert(value, Object, Conversion.Boxing), result.Checked)
                : result;
        }

        private ImmutableArray<BoundExpression>? Box(MethodSymbol method, ImmutableArray<BoundExpression> arguments)
        {
            ImmutableArray<BoundExpression>? result = null;
            for (int i = 0; i < method.ParameterCount && i < arguments.Length; i++)
            {
                ParameterSymbol parameter = method.Parameters[i];
                if (Signatures.IsBoxed(Signatures.FindForParameter(parameter.OriginalDefinition), parameter.RefKind))
                {
                    result = (result ?? arguments).SetItem(i, Convert(arguments[i], Object, Conversion.Boxing));
                }
            }

            return result;
        }

        private BoundExpression Unbox(BoundCall call) => Convert(
            call.Update(
                call.ReceiverOpt, call.InitialBindingReceiverIsSubjectToCloning, call.Method, call.Arguments, call.ArgumentNamesOpt, call.ArgumentRefKindsOpt, call.IsDelegateCall,
                call.Expanded, call.InvokedAsExtensionMethod, call.ArgsToParamsOpt, call.DefaultArguments, call.ResultKind, call.OriginalMethodsOpt, Object),
            call.Type, Conversion.Unboxing);

        private static BoundExpression Convert(BoundExpression value, TypeSymbol type, Conversion conversion) => BoundNodes.Make<BoundConversion>(
            value.Syntax, value, conversion, /* isBaseConversion: */ false, /* checked: */ false, /* explicitCastInCode: */ true, /* constantValueOpt: */ null, /* conversionGroupOpt: */ null, default(InConversionGroupFlags), type);
    }
}
