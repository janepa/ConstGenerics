using System;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Xunit;

namespace ConstGenerics.Tests;

/// <summary>Mistakes with const generics are reported, in words that talk about the code as it's written.</summary>
public sealed class ErrorTests
{
    [Theory]
    // The constant doesn't fit
    [InlineData(/*lang=c#-test*/ "class A { Container<int, \"text\"> x; }", "CG0002 'Value' is a constant of type 'int', so it can't be \"text\"")]
    [InlineData(/*lang=c#-test*/ "class A { Container<string, 5> x; }", "CG0002 'Value' is a constant of type 'string', so it can't be 5")]
    [InlineData(/*lang=c#-test*/ "class A { Container<int, null> x; }", "CG0002 'Value' is a constant of type 'int', so it can't be null")]
    [InlineData(/*lang=c#-test*/ "class A { Container<int, 12.5f> x; }", "CG0002 'Value' is a constant of type 'int', so it can't be 12.5f")]
    [InlineData(/*lang=c#-test*/ "class A { Container<bool, 1> x; }", "CG0002 'Value' is a constant of type 'bool', so it can't be 1")]
    [InlineData(/*lang=c#-test*/ "class A { Container<byte, 256> x; }", "CG0002 'Value' is a constant of type 'byte', so it can't be 256")]
    [InlineData(/*lang=c#-test*/ "class A { Buffer<int, \"s\"> x; }", "CG0002 'Size' is a constant of type 'int', so it can't be \"s\"")]
    [InlineData(/*lang=c#-test*/ "class A { void M() { Tools.Twice<\"s\">(); } }", "CG0002 'N' is a constant of type 'int', so it can't be \"s\"")]
    [InlineData(/*lang=c#-test*/ "class A { Container<byte, 'x'> x; }", "CG0002 'Value' is a constant of type 'byte', so it can't be 'x'")]
    [InlineData(/*lang=c#-test*/ "class A { static T Get<T, T V>(T x) => V; int M() => Get<int, \"s\">(1); }", "CG0002 'V' is a constant of type 'int', so it can't be \"s\"")]
    // A type instead of a constant, and the other way round
    [InlineData(/*lang=c#-test*/ "class A { Container<int, int> x; }", "CG0002 'Value' needs a constant of type 'int', but 'int' is a type")]
    [InlineData(/*lang=c#-test*/ "class A { List<5> x; }", "CG0002 'T' of 'List' is a type, so it can't be 5")]
    // The type of the constant isn't known
    [InlineData(/*lang=c#-test*/ "class A<T> { Container<T, 5> x; }", "CG0002 'Value' is a constant of type 'T', so it can't be 5")]
    [InlineData(/*lang=c#-test*/ "class A<T> { Container<T, default> x; }", "CG0002 'default' needs a known type, and 'T' isn't known here")]
    [InlineData(/*lang=c#-test*/ "class A<Nonesuch N> { }", "CS0246 The type or namespace name 'Nonesuch' could not be found (are you missing a using directive or an assembly reference?)")]
    [InlineData(/*lang=c#-test*/ "class A { void M<Nonesuch N>() { } }", "CS0246 The type or namespace name 'Nonesuch' could not be found (are you missing a using directive or an assembly reference?)")]
    // Another constant than in the base class or the interface
    [InlineData(/*lang=c#-test*/ "class A { public virtual int M<int N>() => N; } class B : A { public override int M<string N>() => 1; }", "CG0002 'N' is a constant of type 'int' in the method that this one overrides or implements")]
    [InlineData(/*lang=c#-test*/ "class A { public virtual void M<T>() { } } class B : A { public override void M<int N>() { } }", "CG0002 'N' is a type in the method that this one overrides or implements")]
    // No constant
    [InlineData(/*lang=c#-test*/ "class A { Container<int, Limits.NotConst> x; }", "CS0426 The type name 'NotConst' does not exist in the type 'Limits'")]
    [InlineData(/*lang=c#-test*/ "class A { Container<int, Limits.Missing> x; }", "CS0426 The type name 'Missing' does not exist in the type 'Limits'")]
    [InlineData(/*lang=c#-test*/ "class A { Container<int, 1 / 0> x; }", "CS0020 Division by constant zero")]
    [InlineData(/*lang=c#-test*/ "class A { Container<int, 2147483647 + 1> x; }", "CS0220 The operation overflows at compile time in checked mode")]
    [InlineData(/*lang=c#-test*/ "class A<T, int N> { Buffer<T, N + Limits.NotConst> x; }", "CS0150 A constant value is expected")]
    [InlineData(/*lang=c#-test*/ "class A<decimal N> { const decimal Copy = N; }", "CS0133 The expression being assigned to 'A<N>.Copy' must be constant")]
    // null
    [InlineData(/*lang=c#-test*/ "class A { object M() => new Container<object, null>(); }", "CS8625 Cannot convert null literal to non-nullable reference type.")]
    [InlineData(/*lang=c#-test*/ "class A { object M() => new Container<string, default>(); }", "CS8625 Cannot convert null literal to non-nullable reference type.")]
    [InlineData(/*lang=c#-test*/ "class A { static T Get<T, T V>() => V; object M() => Get<object, null>(); }", "CS8625 Cannot convert null literal to non-nullable reference type.")]
    // Calculations
    [InlineData(/*lang=c#-test*/ "class A<int N> { Buffer<int, N + 1> M() => new Buffer<int, N + 2>(); }", "CS0029 Cannot implicitly convert type 'Buffer<int, N + 2>' to 'Buffer<int, N + 1>'")]
    [InlineData(/*lang=c#-test*/ "class A<int N> { Buffer<int, N / 0>? x; }", "CG0002 'N / 0' has no value: it divides by zero, or the result is too large for its type")]
    [InlineData(/*lang=c#-test*/ "class A<int N> { Buffer<int, 10 / N> x = new(); static object M() => new A<0>(); }", "CG0002 'new A<0>()' uses '10 / 0', which has no value: it divides by zero, or the result is too large for its type")]
    [InlineData(/*lang=c#-test*/ "class A<int N> : Buffer<int, N + 1> { } class B { Buffer<int, 7> x = new A<5>(); }", "CS0029 Cannot implicitly convert type 'A<5>' to 'Buffer<int, 7>'")]
    [InlineData(/*lang=c#-test*/ "class A<int N> : Buffer<int, N + 1> { } class B<int N> { Buffer<int, N> M() => new A<N>(); }", "CS0029 Cannot implicitly convert type 'A<N>' to 'Buffer<int, N>'")]
    [InlineData(/*lang=c#-test*/ "class A(Buffer<int, A.Size> buffer) { public const int Size = 5; }", "CG0006 The primary constructor of 'A' can't use a constant of 'A' here. Move the constant to another class")]
    // Constraints
    [InlineData(/*lang=c#-test*/ "class R<T, int N> where T : class { } class A { R<int, 5>? x; }", "CS0452 The type 'int' must be a reference type in order to use it as parameter 'T' in the generic type or method 'R<T, N>'")]
    [InlineData(/*lang=c#-test*/ "class R<T, int N> where T : struct { } class A { R<string, 5>? x; }", "CS0453 The type 'string' must be a non-nullable value type in order to use it as parameter 'T' in the generic type or method 'R<T, N>'")]
    [InlineData(/*lang=c#-test*/ "class R<T, T V> where T : System.Numerics.INumber<T> { } class A { R<string, \"a\">? x; }", "CS0311 The type 'string' cannot be used as type parameter 'T' in the generic type or method 'R<T, V>'. There is no implicit reference conversion from 'string' to 'System.Numerics.INumber<string>'.")]
    [InlineData(/*lang=c#-test*/ "interface I<int N> { } class S<int N> : I<N> { } class R<T, int N> where T : I<N> { } class A { R<S<3>, 4>? x; }", "CS0311 The type 'S<3>' cannot be used as type parameter 'T' in the generic type or method 'R<T, N>'. There is no implicit reference conversion from 'S<3>' to 'I<4>'.")]
    [InlineData(/*lang=c#-test*/ "class S<int N> { } class A { void M<T>() where T : S<5> { } void K() => M<S<6>>(); }", "CS0311 The type 'S<6>' cannot be used as type parameter 'T' in the generic type or method 'A.M<T>()'. There is no implicit reference conversion from 'S<6>' to 'S<5>'.")]
    [InlineData(/*lang=c#-test*/ "class A<T, int N> where T : Buffer<int, N + 1> { } class B { A<Buffer<int, 7>, 5>? x; }", "CS0311 The type 'Buffer<int, 7>' cannot be used as type parameter 'T' in the generic type or method 'A<T, N>'. There is no implicit reference conversion from 'Buffer<int, 7>' to 'Buffer<int, 6>'.")]
    [InlineData(/*lang=c#-test*/ "class A { static void M<T, int N>(T t) where T : Buffer<int, N + 1> { } void Go() => M<Buffer<int, 7>, 5>(new()); }", "CS0311 The type 'Buffer<int, 7>' cannot be used as type parameter 'T' in the generic type or method 'A.M<T, N>(T)'. There is no implicit reference conversion from 'Buffer<int, 7>' to 'Buffer<int, 6>'.")]
    [InlineData(/*lang=c#-test*/ "class A<int N> : Buffer<int, 5 / N> { } class B { object x = new A<0>(); }", "CG0002 '5 / 0' has no value: it divides by zero, or the result is too large for its type")]
    [InlineData(/*lang=c#-test*/ "class A<int N> : A<N - 1> { }", "CS0146 Circular base type dependency involving 'A<N - 1>' and 'A<N>'")]
    [InlineData(/*lang=c#-test*/ "interface I<T> { } class A<int N> : I<A<N + 1>> { }", "CG0007 'A<N>' never ends: its base types, constraints or fields use it again with other constants, and so on")]
    [InlineData(/*lang=c#-test*/ "interface I<T> { } class A<int N> : I<A<(N > 0 ? N - 1 : 0)>> { }", "CG0007 'A<N>' never ends: its base types, constraints or fields use it again with other constants, and so on")]
    [InlineData(/*lang=c#-test*/ "class B<T> { } interface I<int K> { void M<T, int N>() where T : Buffer<int, N + K>; } class A : I<0> { public void M<T, int N>() where T : Buffer<int, N> { } }", "CG0006 'A.M<T, N>()' can't override or implement 'I<0>.M<T, N>()': with these constants, there are fewer calculations in the constraints than there")]
    [InlineData(/*lang=c#-test*/ "abstract class I<int K> { public abstract void M<T, int N>() where T : Buffer<int, N + K>; } class A : I<0> { public override void M<T, int N>() { } }", "CG0006 'A.M<T, N>()' can't override or implement 'I<0>.M<T, N>()': with these constants, there are fewer calculations in the constraints than there")]
    [InlineData(/*lang=c#-test*/ "ref struct A<int N> { public int M() => new Buffer<int, N + 1>().Length; }", "CG0006 The members of a ref struct, such as 'A', can't use calculated constants")]
    [InlineData(/*lang=c#-test*/ "class A<T, int N> where T : N { }", "CS0456 Type parameter 'N' has the 'struct' constraint so 'N' cannot be used as a constraint for 'T'")]
    [InlineData(/*lang=c#-test*/ "class A<T, int N> where T : Buffer<int, \"s\"> { }", "CG0002 'Size' is a constant of type 'int', so it can't be \"s\"")]
    [InlineData(/*lang=c#-test*/ "class R<T, int N> where T : notnull { } class A { R<string?, 5>? x; }", "CS8714 The type 'string?' cannot be used as type parameter 'T' in the generic type or method 'R<T, N>'. Nullability of type argument 'string?' doesn't match 'notnull' constraint.")]
    [InlineData(/*lang=c#-test*/ "class A<T, int N> where M : class { }", "CS0699 'A<T, N>' does not define type parameter 'M'")]
    [InlineData(/*lang=c#-test*/ "class A<int N> where N : class { } class B { object x = new A<5>(); }", "CS0452 The type '5' must be a reference type in order to use it as parameter 'N' in the generic type or method 'A<N>'")]
    [InlineData(/*lang=c#-test*/ "class A<int N> where N : IDisposable { public int P => N; } class B { object x = new A<5>(); }", "CS0315 The type '5' cannot be used as type parameter 'N' in the generic type or method 'A<N>'. There is no boxing conversion from '5' to 'System.IDisposable'.")]
    // Parts of a class that don't fit together
    [InlineData(/*lang=c#-test*/ "partial class A<int N> { } partial class A<string N> { }", "CS1067 Partial declarations of 'A<N>' must have the same type parameter names and variance modifiers in the same order")]
    [InlineData(/*lang=c#-test*/ "partial class A<int N> { } partial class A<M> { }", "CS1067 Partial declarations of 'A<N>' must have the same type parameter names and variance modifiers in the same order")]
    [InlineData(/*lang=c#-test*/ "partial interface I<in T, int N> { } partial interface I<T, N> { }", "CS1067 Partial declarations of 'I<T, N>' must have the same type parameter names and variance modifiers in the same order")]
    // Patterns
    [InlineData(/*lang=c#-test*/ "class A<int N> { int M(int v) { switch (v) { case N: return 1; case N: return 2; } return 0; } }", "CS8120 The switch case is unreachable. It has already been handled by a previous case or it is impossible to match.")]
    [InlineData(/*lang=c#-test*/ "class A<int N> { bool M(string v) => v is N; }", "CS0029 Cannot implicitly convert type 'int' to 'string'")]
    [InlineData(/*lang=c#-test*/ "class A<int N> { int M(int v) => v switch { N => 1 }; }", "CS8509 The switch expression does not handle all possible values of its input type (it is not exhaustive). For example, the pattern 'not N' is not covered.")]
    // Recursion that never ends
    [InlineData(/*lang=c#-test*/ "class A { static int F<int N>() => F<N + 1>(); }", "CG0007 'A.F<N + 1>()' never ends: it uses 'A.F<N + 2>()', which uses 'A.F<N + 3>()', and so on")]
    [InlineData(/*lang=c#-test*/ "class A { static int Sum<int N>() => N == 0 ? 0 : N + Sum<N - 1>(); int M() => Sum<-1>(); }", "CG0007 'A.Sum<-1>()' never ends: it uses 'A.Sum<-2>()', which uses 'A.Sum<-3>()', and so on")]
    [InlineData(/*lang=c#-test*/ "class Matrix<int R> { Matrix<R + 1> Taller { get; } = new(); }", "CG0007 'new Matrix<R + 1>()' never ends: it uses 'new Matrix<R + 2>()', which uses 'new Matrix<R + 3>()', and so on")]
    [InlineData(/*lang=c#-test*/ "class A<int N> { static int Count = A<N + 1>.Count + 1; }", "CG0007 'the static fields of A<N + 1>' never ends: it uses 'the static fields of A<N + 2>', which uses 'the static fields of A<N + 3>', and so on")]
    [InlineData(/*lang=c#-test*/ "class A<int N> : A<N + 1> { }", "CS0146 Circular base type dependency involving 'A<N + 1>' and 'A<N>'")]
    // Other
    [InlineData(/*lang=c#-test*/ "class A { Buffer<int> x; }", "CS0305 Using the generic type 'Buffer<T, Size>' requires 2 type arguments")]
    [InlineData(/*lang=c#-test*/ "class A { void M() { Container<int, 5> a = new Container<int, 6>(); } }", "CS0029 Cannot implicitly convert type 'Container<int, 6>' to 'Container<int, 5>'")]
    [InlineData(/*lang=c#-test*/ "class A<int N, int N> { }", "CS0692 Duplicate type parameter 'N'")]
    [InlineData(/*lang=c#-test*/ "class A<in T> { }", "CS1960 Invalid variance modifier. Only interface and delegate type parameters can be specified as variant.")]
    public void Reports(string code, string expected) => Assert.Contains(expected, Language.Problems(Language.Compile(Language.Prelude + code)));

    /// <summary>The compiler can find either of them first.</summary>
    [Fact]
    public void ReportsTwoTypesThatNeverEnd()
    {
        string[] endless = ["CG0007 'A<N>' never ends", "CG0007 'B<N>' never ends"];
        string[] problems = [.. Language.Problems(Language.Compile(Language.Prelude + "interface I<T> { } class A<int N> : I<B<N + 1>> { } class B<int N> : I<A<N>> { }"))];
        Assert.Contains(problems, problem => endless.Any(problem.StartsWith));
    }

    /// <summary>The compiler would crash if it went on without the error.</summary>
    [Theory]
    [InlineData("#pragma warning disable\n")]
    [InlineData("#pragma warning disable CG0002\n")]
    public void CannotBeHidden(string pragma) => Assert.Equal(
        ["CG0002 'Size' is a constant of type 'int', so it can't be \"s\""],
        Language.Problems(Language.Compile(pragma + Language.Prelude + "class A { object M() => new Buffer<int, \"s\">(); }")));

    // lang=c#-test
    [Theory]
    [InlineData("class A<int N> { public int P => N; string S => nameof(N); Type T => typeof(N); }")]
    [InlineData("class A { int M() { const int Local = 5; return new Container<int, Local>().Get(); } }")] // no warning that Local isn't used
    [InlineData("class A<int N> where N : new() { public int P => N; } class B { object x = new A<5>(); }")]
    [InlineData("class A<int N> where N : notnull { public int P => N; } class B { object x = new A<5>(); }")]
    [InlineData("class A { int M<int N>() where N : unmanaged => N; int K() => M<5>(); }")]
    [InlineData("interface I<in T, out U> { }")]
    [InlineData("class A { void M(int a, int b) { F(a < 4, b > (1)); } void F(bool x, bool y) { } }")]
    [InlineData("class A { unsafe void M(int* p, List<int[]> l, Dictionary<string, (int, int?)> d) { } }")]
    public void Accepts(string code) => Assert.Empty(Language.Problems(Language.Compile(Language.Prelude + code)));

    /// <summary>An editor adds the libraries of a project one after another. Until this one is there, the compiler would go round in circles.</summary>
    [Theory]
    [InlineData("class A<T> { int M<U, int N>(U u) where U : A<(N > 5 ? 1 : 2)> => 1; }")]
    [InlineData("class A<int N> { } class B<T, int N> where T : A<N + 1> { }")]
    [InlineData("class A<int N> { } class B { void M() { void Local<T, int N>() where T : A<N + 1> { } } }")]
    [InlineData("interface I<int N> { } class A<int N> : I<N + 1> { } struct S<int N> { S2<N + 1> F; } struct S2<int N> { }")]
    public void EndsWithoutTheRuntimeLibrary([StringSyntax(Language.CSharp)] string code)
    {
        var compilation = Language.Compile(code);
        compilation = compilation.RemoveReferences(compilation.References.Where(r => r.Display!.EndsWith("ConstGenerics.dll", StringComparison.Ordinal)));
        Assert.NotEmpty(Language.Problems(compilation));
    }

    [Fact]
    public void ReportsAMissingRuntimeLibrary()
    {
        Assert.SkipWhen(CompilerExtension.InEditor, "An editor adds the libraries of a project one after another");
        var compilation = Language.Compile("class A<int N> { public int P => N; } class B { A<5> a = new(); }");
        compilation = compilation.RemoveReferences(System.Linq.Enumerable.Where(compilation.References, r => r.Display!.EndsWith("ConstGenerics.dll", StringComparison.Ordinal)));
        Assert.All(Language.Problems(compilation), problem => Assert.StartsWith("CS0518 Predefined type 'ConstGenerics.End'", problem));
        Assert.NotEmpty(Language.Problems(compilation));
    }
}
