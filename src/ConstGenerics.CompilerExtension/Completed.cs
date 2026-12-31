using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;

namespace ConstGenerics;

/// <summary>
/// Makes objects of our classes that derive from the compiler's. Another version of the compiler can have an abstract member that such a class
/// doesn't know, for example because it was renamed: 5.12 has <c>GetCallerUnsafeMode</c>, and 5.15 has <c>GetRequiresUnsafeMode</c>. .NET would
/// refuse the whole class then. So our classes are abstract, and the class that is really used is made here, with all that is missing.
/// </summary>
internal static class Completed
{
    private static readonly ConcurrentDictionary<Type, Type> Types = new();

    private static readonly ModuleBuilder Module = MakeModule();

    public static T Create<T>(params object?[] arguments) => (T)Activator.CreateInstance(TypeOf(typeof(T)), arguments);

    /// <exception cref="MissingMemberException">A member is missing that can't just return 0 or false.</exception>
    public static Type TypeOf(Type type)
    {
        lock (Module)
        {
            return Types.GetOrAdd(type, Make);
        }
    }

    private static ModuleBuilder MakeModule()
    {
        AssemblyBuilder assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("ConstGenerics.Completed"), AssemblyBuilderAccess.Run);
        ConstructorInfo attribute = typeof(IgnoresAccessChecksToAttribute).GetConstructors(Patches.All).Single(c => !c.IsStatic);
        foreach (string name in new[] { "Microsoft.CodeAnalysis", "Microsoft.CodeAnalysis.CSharp", typeof(Completed).Assembly.GetName().Name })
        {
            assembly.SetCustomAttribute(new CustomAttributeBuilder(attribute, [name]));
        }

        return assembly.DefineDynamicModule("ConstGenerics.Completed");
    }

    private static Type Make(Type type)
    {
        const BindingFlags Instance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        TypeBuilder builder = Module.DefineType(type.FullName!, TypeAttributes.Public | TypeAttributes.Sealed, type);
        foreach (ConstructorInfo constructor in type.GetConstructors(Instance))
        {
            Type[] parameters = [.. constructor.GetParameters().Select(p => p.ParameterType)];
            ILGenerator code = builder.DefineConstructor(MethodAttributes.Public, CallingConventions.Standard, parameters).GetILGenerator();
            for (int i = 0; i <= parameters.Length; i++)
            {
                code.Emit(OpCodes.Ldarg, (short)i);
            }

            code.Emit(OpCodes.Call, constructor);
            code.Emit(OpCodes.Ret);
        }

        foreach (MethodInfo method in type.GetMethods(Instance).Where(m => m.IsAbstract))
        {
            Type result = method.ReturnType;
            if (method.IsGenericMethodDefinition || !result.IsValueType)
            {
                throw new MissingMemberException(type.Name, method.Name);
            }

            ILGenerator code = builder.DefineMethod(
                method.Name, MethodAttributes.Public | MethodAttributes.Virtual | MethodAttributes.HideBySig, result, [.. method.GetParameters().Select(p => p.ParameterType)]).GetILGenerator();
            if (result != typeof(void))
            {
                code.Emit(OpCodes.Ldloc, code.DeclareLocal(result));
            }

            code.Emit(OpCodes.Ret);
        }

        return builder.CreateTypeInfo()!.AsType();
    }
}
