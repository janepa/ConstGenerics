using System;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Reflection;

namespace ConstGenerics;

/// <summary>
/// Finds the code of a method that uses types such as <c>Matrix&lt;Rows + 1, Columns&gt;</c>.
/// <para>
/// .NET doesn't calculate with types. For <c>Rows</c> 2, <c>Matrix&lt;Binary&lt;…&gt;, …&gt;</c> and <c>Matrix&lt;3, …&gt;</c> are
/// different types to it. So the compiler moves the code of the method to a hidden generic one, which has a type parameter for
/// each calculated constant. This calculates them, and finds the hidden method for the results.
/// </para>
/// </summary>
/// <typeparam name="TOwner">The type that has the method.</typeparam>
/// <typeparam name="TNumber">The number at the end of the method's name.</typeparam>
/// <typeparam name="TArguments">Its type arguments, as <see cref="Arguments{T, TRest}"/>.</typeparam>
[EditorBrowsable(EditorBrowsableState.Never)]
[RequiresDynamicCode("Calculated constants, such as the 'N + 1' of 'Buffer<byte, N + 1>', need types that .NET makes at run time.")]
[RequiresUnreferencedCode("Calculated constants, such as the 'N + 1' of 'Buffer<byte, N + 1>', use methods that trimming removes.")]
public static class Method<TOwner, TNumber, TArguments>
    where TNumber : struct, IConst<int>
{
    /// <summary>Where the code of the method is.</summary>
    /// <remarks>A static readonly field: once it has a value, the JIT compiler calls the method directly.</remarks>
    [SuppressMessage("Design", "CA1000", Justification = "Only the compiler uses it.")]
    public static readonly nint Pointer = Methods.Find(typeof(TOwner), "|" + TNumber.Value, typeof(TArguments));
}

/// <summary>A list of type arguments: the first, and the others.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct Arguments<T, TRest>;

/// <summary>The end of a list of type arguments.</summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct NoArguments;

[RequiresDynamicCode("See Method.")]
[RequiresUnreferencedCode("See Method.")]
internal static class Methods
{
    public static nint Find(Type owner, string ending, Type arguments)
    {
        MethodInfo method = owner.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .Single(m => m.Name.EndsWith(ending, StringComparison.Ordinal));
        Type[] list = [];
        for (Type rest = arguments; rest.IsGenericType; rest = rest.GetGenericArguments()[1])
        {
            list = [.. list, Calculate(rest.GetGenericArguments()[0])];
        }

        return method.MakeGenericMethod(list).MethodHandle.GetFunctionPointer();
    }

    /// <summary>
    /// The type that stands for the result of a calculation: the same that the compiler uses where it knows the result. If there
    /// is none, because of an overflow, the calculation stays. It fails when the program really uses it.
    /// </summary>
    private static Type Calculate(Type type)
    {
        if (!type.IsGenericType || type.Namespace != typeof(Methods).Namespace)
        {
            return type;
        }

        Type definition = type.GetGenericTypeDefinition();
        if (definition == typeof(Binary<,,,,>) || definition == typeof(Cast<,,>) || definition == typeof(Choice<,,,>))
        {
            PropertyInfo property = type.GetProperty(nameof(IConst<int>.Value))!;
            try
            {
                return Encode(property.GetValue(null)!, property.PropertyType);
            }
            catch (Exception e) when (e is TargetInvocationException or TypeInitializationException)
            {
                return type;
            }
        }

        // Boxed<int, Binary<…>>
        return definition.MakeGenericType([.. type.GetGenericArguments().Select(Calculate)]);
    }

    private static Type Encode(object value, Type type)
    {
        if (type.IsEnum)
        {
            object number = Result.WithoutEnum(value);
            return typeof(EnumConst<,,>).MakeGenericType(type, number.GetType(), Encode(number, number.GetType()));
        }

        if (value is decimal parts)
        {
            return typeof(Dec<,,,>).MakeGenericType([.. decimal.GetBits(parts).Select(part => Encode(part, typeof(int)))]);
        }

        string name = value is string ? "Str" : Values.Structs[Values.TypeOf(value)];
        return Library(name + "`1").MakeGenericType(Values.ToDigits(value).Reverse()
            .Aggregate(typeof(End), (rest, digit) => typeof(Hex<,>).MakeGenericType(Library("D" + digit), rest)));

        static Type Library(string name) => typeof(Methods).Assembly.GetType($"{Names.Namespace}.{name}", throwOnError: true)!;
    }
}

/// <summary>
/// Marks the type of a parameter, a return value or a field that contains a calculated constant. .NET sees an <c>object</c> there,
/// because it doesn't know that <c>Matrix&lt;Rows + 1, Columns&gt;</c> with 2 rows is <c>Matrix&lt;3, …&gt;</c>. The compiler reads the real type from here.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class Calculated<T>
{
    private Calculated()
    {
    }
}
