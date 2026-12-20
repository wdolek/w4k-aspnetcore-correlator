using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using W4k.AspNetCore.Correlator.Context;
using W4k.AspNetCore.Correlator.Context.Types;
using W4k.AspNetCore.Correlator.Http;
using W4k.AspNetCore.Correlator.Logging;
using W4k.AspNetCore.Correlator.Options;

namespace W4k.AspNetCore.Correlator;

internal class CorrelatorMiddleware
{
    private readonly RequestDelegate _next;
    private readonly CorrelatorOptions _options;
    private readonly ICorrelationScopeFactory _scopeFactory;
    private readonly ICorrelationEmitter _emitter;
    private readonly ILogger _logger;

    private readonly Func<object, Task> _emitCallback;

    public CorrelatorMiddleware(
        RequestDelegate next,
        IOptions<CorrelatorOptions> options,
        ICorrelationScopeFactory correlationScopeFactory,
        ICorrelationEmitter correlationEmitter,
        ILogger<CorrelatorMiddleware> logger)
    {
        _next = next;
        _options = options.Value;
        _scopeFactory = correlationScopeFactory;
        _emitter = correlationEmitter;
        _logger = logger;

        _emitCallback = OnStartingEmit;
    }

    public async Task Invoke(HttpContext httpContext)
    {
        _logger.CorrelatedRequestBegin();

        using (var correlationScope = _scopeFactory.CreateScope(httpContext))
        {
            await Invoke(httpContext, correlationScope.CorrelationContext);
        }

        _logger.CorrelatedRequestEnd();
    }

    private async Task Invoke(HttpContext httpContext, CorrelationContext correlationContext)
    {
        // reject request with invalid correlation ID before processing
        if (_options.InvalidValuePolicy == InvalidCorrelationPolicy.Reject && correlationContext is InvalidCorrelationContext)
        {
            _logger.RejectingInvalidCorrelation();
            httpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        // emit correlation ID back to caller in response headers
        // (reuse cached _emitCallback delegate to avoid a per-request closure + delegate allocation;
        // EmitState carries both HttpContext and CorrelationContext because OnStarting may fire
        // after the correlation scope exits, e.g. on empty-body responses)
        if (_options.Emit.Settings != HeaderPropagation.NoPropagation)
        {
            httpContext.Response.OnStarting(_emitCallback, new EmitState(httpContext, correlationContext));
        }

        var correlationId = correlationContext.CorrelationId;

        // assign correlation ID to ASP.NET `TraceIdentifier` property
        // (causes correlation ID to appear in trace logs instead of generated trace ID)
        if (_options.ReplaceTraceIdentifier && !correlationId.IsEmpty)
        {
            // check log level before reading TraceIdentifier: Kestrel allocates it lazily on first access,
            // and we are about to overwrite it anyway
            if (_logger.IsEnabled(LogLevel.Information))
            {
                _logger.ReplacingTraceIdentifier(httpContext.TraceIdentifier);
            }

            httpContext.TraceIdentifier = correlationId;
        }

        // create logging scope or await next middleware right away
        // (state is shared via scope provider with other logger instances)
        if (_options.LoggingScope.IncludeScope && !correlationId.IsEmpty)
        {
            await InvokeWithLoggingScope(httpContext, _options.LoggingScope.CorrelationKey, correlationId);
        }
        else
        {
            await _next.Invoke(httpContext);
        }
    }

    private async Task InvokeWithLoggingScope(
        HttpContext httpContext,
        string correlationKey,
        CorrelationId correlationId)
    {
        using (_logger.BeginScope(new CorrelatedLoggerState(correlationKey, correlationId)))
        {
            await _next.Invoke(httpContext);
        }
    }

    private Task OnStartingEmit(object state)
    {
        var emitState = (EmitState)state;
        return _emitter.Emit(emitState.HttpContext, emitState.CorrelationContext);
    }

    private sealed class EmitState
    {
        public EmitState(HttpContext httpContext, CorrelationContext correlationContext)
        {
            HttpContext = httpContext;
            CorrelationContext = correlationContext;
        }

        public HttpContext HttpContext { get; }

        public CorrelationContext CorrelationContext { get; }
    }
}