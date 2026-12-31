using System;
using System.Collections.Generic;

namespace ConstGenerics;

/// <summary>Does something with each item once, but not before <see cref="Start"/>. Items that come earlier wait for it.</summary>
internal sealed class WaitingList<T>(Action<T> action)
{
    private readonly HashSet<T> _items = [];
    private bool _isStarted;

    public T[] Items
    {
        get
        {
            lock (_items)
            {
                return [.. _items];
            }
        }
    }

    public void Add(T item)
    {
        lock (_items)
        {
            if (!_items.Add(item) || !_isStarted)
            {
                return;
            }
        }

        action(item);
    }

    public void Start()
    {
        T[] waiting;
        lock (_items)
        {
            waiting = _isStarted ? [] : [.. _items];
            _isStarted = true;
        }

        foreach (T item in waiting)
        {
            action(item);
        }
    }
}
