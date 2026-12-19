using System;
using System.Collections;
using System.Collections.Generic;

namespace W4k.AspNetCore.Correlator.Logging;

// Implements IReadOnlyList<KeyValuePair<string, object>> so structured logging providers can take
// the zero-allocation indexed fast path instead of boxing an enumerator on every log entry.
// This matches the BCL pattern (e.g. FormattedLogValues and [LoggerMessage]-generated state types).
// Members are implemented explicitly to keep list/indexer API off the type's own surface.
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

    int IReadOnlyCollection<KeyValuePair<string, object>>.Count => 1;

    KeyValuePair<string, object> IReadOnlyList<KeyValuePair<string, object>>.this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNotEqual(index, 0);
            return new KeyValuePair<string, object>(_key, _correlationId);
        }
    }

    public override string ToString() =>
        _formatted ??= $"{_key}:{_correlationId.Value}";

    IEnumerator<KeyValuePair<string, object>> IEnumerable<KeyValuePair<string, object>>.GetEnumerator()
    {
        yield return new KeyValuePair<string, object>(_key, _correlationId);
    }

    IEnumerator IEnumerable.GetEnumerator() =>
        ((IEnumerable<KeyValuePair<string, object>>)this).GetEnumerator();
}