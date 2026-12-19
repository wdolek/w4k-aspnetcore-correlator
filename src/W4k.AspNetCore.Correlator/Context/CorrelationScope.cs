using System;

namespace W4k.AspNetCore.Correlator.Context;

internal readonly struct CorrelationScope : IDisposable
{
    private readonly CorrelationContextContainer _container;

    public CorrelationScope(CorrelationContextContainer container, CorrelationContext correlationContext)
    {
        _container = container;
        CorrelationContext = correlationContext;
    }

    public CorrelationContext CorrelationContext { get; }

    public void Dispose() => _container?.Dispose();
}