using System;
using System.Collections;
using System.Collections.Generic;

namespace W4k.AspNetCore.Correlator.Logging;

internal sealed class CorrelatedLoggerState : IReadOnlyList<KeyValuePair<string, object>>
{
    private readonly string _key;
    private readonly CorrelationId _correlationId;
    private string? _formatted;

    public CorrelatedLoggerState(string key, CorrelationId correlationId)
    {
        _key = key;
        _correlationId = correlationId;
    }

    public int Count => 1;

    public KeyValuePair<string, object> this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNotEqual(index, 0);
            return new KeyValuePair<string, object>(_key, _correlationId);
        }
    }

    public override string ToString() =>
        _formatted ??= $"{_key}:{_correlationId.Value}";

    public IEnumerator<KeyValuePair<string, object>> GetEnumerator()
    {
        yield return new KeyValuePair<string, object>(_key, _correlationId);
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}