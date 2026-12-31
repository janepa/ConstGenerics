using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace ConstGenerics.Examples;

// Fast code that depends on a fixed size. .NET compiles it for each number separately: the capacity isn't read from a field,
// and only one of the two ways to find the index stays.

internal static class RingBufferExample
{
    public static void Run()
    {
        var last = new RingBuffer<string, 3>();
        foreach (string page in new[] { "home", "news", "sports", "weather" })
        {
            last.Add(page);
        }

        Console.WriteLine($"Last pages: {string.Join(", ", last)}");

        var average = new MovingAverage<double, 4>();
        double[] temperatures = [20, 21, 25, 22, 20, 17];
        Console.WriteLine($"Averages: {string.Join(" ", temperatures.Select(t => FormattableString.Invariant($"{average.Add(t):0.0}")))}");
    }
}

/// <summary>Keeps the last items that were added.</summary>
public class RingBuffer<T, int Capacity> : IReadOnlyCollection<T>
{
    private const bool IsPowerOfTwo = (Capacity & (Capacity - 1)) == 0;

    private readonly T[] _items = new T[Capacity];
    private int _added;

    public int Count => Math.Min(_added, Capacity);

    public void Add(T item) => _items[IndexOf(_added++)] = item;

    public IEnumerator<T> GetEnumerator()
    {
        for (int i = _added - Count; i < _added; i++)
        {
            yield return _items[IndexOf(i)];
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary><c>&amp;</c> is faster than <c>%</c>, but only right for 2, 4, 8 and so on.</summary>
    private static int IndexOf(int i) => IsPowerOfTwo ? i & (Capacity - 1) : i % Capacity;
}

/// <summary>Passes its own constant on.</summary>
public class MovingAverage<T, int Window>
    where T : INumber<T>
{
    private readonly RingBuffer<T, Window> _values = new();

    public T Add(T value)
    {
        _values.Add(value);
        return _values.Aggregate(T.Zero, (sum, next) => sum + next) / T.CreateChecked(_values.Count);
    }
}
