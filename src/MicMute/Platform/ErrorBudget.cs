using System;
using System.Collections.Generic;

namespace MicMute;

/// <summary>Allows a limited number of errors within a time window.</summary>
internal sealed class ErrorBudget
{
    private readonly Queue<long> _spent = new();
    private readonly int _maximum;
    private readonly long _windowMs;

    public ErrorBudget(int maximum, TimeSpan window)
    {
        _maximum = maximum;
        _windowMs = (long)window.TotalMilliseconds;
    }

    public bool TrySpend(long nowMs)
    {
        while (_spent.Count > 0 && nowMs - _spent.Peek() >= _windowMs) _spent.Dequeue();
        if (_spent.Count >= _maximum) return false;
        _spent.Enqueue(nowMs);
        return true;
    }
}
