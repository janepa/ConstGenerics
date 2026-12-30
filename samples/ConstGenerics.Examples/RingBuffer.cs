using System;
using System.Collections;
using System.Collections.Generic;

namespace ConstGenerics.Examples;

/// <summary>Keeps the last items that were added.</summary>
public class RingBuffer<T, int Capacity> : IEnumerable<T>
{
    private readonly T[] _items = new T[Capacity];
    private int _added;

    public void Add(T item) => _items[_added++ % Capacity] = item;

    public IEnumerator<T> GetEnumerator()
    {
        for (int i = Math.Max(0, _added - Capacity); i < _added; i++)
        {
            yield return _items[i % Capacity];
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
