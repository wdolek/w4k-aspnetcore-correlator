using System;
using System.Threading;
using Microsoft.AspNetCore.Http;
using W4k.AspNetCore.Correlator.Context.Types;

namespace W4k.AspNetCore.Correlator.Context;

internal class CorrelationContextContainer
    : ICorrelationScopeFactory, ICorrelationContextAccessor, IDisposable
{
    private static readonly AsyncLocal<CorrelationContext?> LocalContext = new();

    private readonly ICorrelationContextFactory _correlationContextFactory;

    public CorrelationContextContainer(ICorrelationContextFactory correlationContextFactory)
    {
        _correlationContextFactory = correlationContextFactory;
    }

    public CorrelationContext CorrelationContext => LocalContext.Value ?? EmptyCorrelationContext.Instance;

    public CorrelationScope CreateScope(HttpContext httpContext)
    {
        var correlationContext = _correlationContextFactory.CreateContext(httpContext) ?? EmptyCorrelationContext.Instance;
        LocalContext.Value = correlationContext;

        return new CorrelationScope(this, correlationContext);
    }

    public void Dispose() => LocalContext.Value = null;
}