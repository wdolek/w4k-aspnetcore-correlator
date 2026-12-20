using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using W4k.AspNetCore.Correlator.Context;
using W4k.AspNetCore.Correlator.Context.Types;
using W4k.AspNetCore.Correlator.Http.Extensions;
using W4k.AspNetCore.Correlator.Options;

namespace W4k.AspNetCore.Correlator.Http;

/// <summary>
/// Delegating HTTP message handler handling correlation ID in outgoing request.
/// </summary>
public sealed class CorrelatorHttpMessageHandler : DelegatingHandler
{
    private readonly PropagationSettings _settings;
    private readonly ICorrelationContextAccessor _correlationContextAccessor;

    /// <summary>
    /// Initializes a new instance of the <see cref="CorrelatorHttpMessageHandler"/> class.
    /// </summary>
    /// <param name="settings">Propagation settings.</param>
    /// <param name="correlationContextAccessor">Correlation context accessor.</param>
    public CorrelatorHttpMessageHandler(
        PropagationSettings settings,
        ICorrelationContextAccessor correlationContextAccessor)
    {
        ArgumentNullException.ThrowIfNull(correlationContextAccessor);

        _settings = settings;
        _correlationContextAccessor = correlationContextAccessor;
    }

    /// <inheritdoc />
    protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        HandleCorrelationIdForwarding(request);

        return base.Send(request, cancellationToken);
    }

    /// <inheritdoc />
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        HandleCorrelationIdForwarding(request);

        return base.SendAsync(request, cancellationToken);
    }

    /// <summary>
    /// Handles correlation ID forwarding.
    /// </summary>
    /// <param name="request">HTTP request message.</param>
    private void HandleCorrelationIdForwarding(HttpRequestMessage request)
    {
        if (_settings.Settings == HeaderPropagation.NoPropagation)
        {
            return;
        }

        var correlationContext = _correlationContextAccessor.CorrelationContext;
        if (correlationContext.CorrelationId.IsEmpty)
        {
            return;
        }

        var headerName = (_settings.Settings, correlationContext) switch
        {
            (HeaderPropagation.UsePredefinedHeaderName, _) => _settings.HeaderName,
            (HeaderPropagation.KeepIncomingHeaderName, RequestCorrelationContext requestCorrelationContext) => requestCorrelationContext.Header,
            (HeaderPropagation.KeepIncomingHeaderName, GeneratedCorrelationContext) => _settings.HeaderName,
            (HeaderPropagation.KeepIncomingHeaderName, RegeneratedCorrelationContext regeneratedCorrelationContext) => regeneratedCorrelationContext.Header,
            _ => null,
        };

        if (!string.IsNullOrEmpty(headerName))
        {
            request.Headers.AddHeaderIfNotSet(headerName, correlationContext.CorrelationId);
        }
    }
}