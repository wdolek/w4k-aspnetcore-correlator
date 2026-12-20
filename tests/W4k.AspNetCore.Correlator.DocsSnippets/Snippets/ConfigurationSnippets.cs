using System;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using W4k.AspNetCore.Correlator.Options;

namespace W4k.AspNetCore.Correlator.DocsSnippets.Snippets;

internal static class ConfigurationSnippets
{
    public static void AdjustDefault(WebApplicationBuilder builder)
    {
        #region config-adjust-default
        builder.Services.AddDefaultCorrelator(
            correlatorOptions =>
            {
                // disable correlation ID factory
                // - correlation ID won't be generated
                // --> if correlation ID not received, empty value is used
                correlatorOptions.Factory = null;

                // expect correlation ID in "X-CID" header only
                // (clearing default headers first, then adding single entry)
                correlatorOptions.ReadFrom.Clear();
                correlatorOptions.ReadFrom.Add("X-CID");

                // return correlation ID in response, use custom header
                correlatorOptions.Emit = PropagationSettings.PropagateAs("X-RID");

                // forward via message handler
                // - when correlation ID received, using same header name ("X-CID")
                // - when correlation ID not received and generated, sending it with default header
                correlatorOptions.Forward = PropagationSettings.KeepIncomingHeaderName();

                // replace `HttpContext.TraceIdentifier`
                correlatorOptions.ReplaceTraceIdentifier = true;

                // create logging scope with default key
                correlatorOptions.LoggingScope = LoggingScopeSettings.IncludeLoggingScope();
            });
        #endregion
    }

    public static void Factory(CorrelatorOptions correlatorOptions)
    {
        #region config-factory
        // default
        correlatorOptions.Factory =
            (_) => CorrelationId.FromString(Guid.NewGuid().ToString("D"));

        // custom (don't try this at home!)
        correlatorOptions.Factory =
            (_) => CorrelationId.FromString("hello world!");

        // disable generating
        correlatorOptions.Factory = null;
        #endregion
    }

    public static void ReadFrom(CorrelatorOptions correlatorOptions)
    {
        #region config-read-from
        // add after default headers
        correlatorOptions.ReadFrom.Add("X-Yet-Another-Request-ID");

        // read only from given header
        correlatorOptions.ReadFrom.Clear();
        correlatorOptions.ReadFrom.Add("X-This-Is-Only-Possible-Correlation-ID-Now");
        #endregion
    }

    public static void InvalidPolicy(CorrelatorOptions correlatorOptions)
    {
        #region config-invalid-policy
        // keep empty correlation ID (default)
        correlatorOptions.InvalidValuePolicy = InvalidCorrelationPolicy.KeepEmpty;

        // generate new correlation ID when received value is invalid
        correlatorOptions.InvalidValuePolicy = InvalidCorrelationPolicy.GenerateNew;

        // reject request with 400 Bad Request when received value is invalid
        correlatorOptions.InvalidValuePolicy = InvalidCorrelationPolicy.Reject;
        #endregion
    }

    public static void NoPropagation(CorrelatorOptions correlatorOptions)
    {
        #region config-no-propagation
        // don't expose correlation ID in HTTP response
        correlatorOptions.Emit = PropagationSettings.NoPropagation;

        // don't forward correlation ID to subsequent requests
        correlatorOptions.Forward = PropagationSettings.NoPropagation;
        #endregion
    }

    public static void KeepIncoming(CorrelatorOptions correlatorOptions)
    {
        #region config-keep-incoming
        // if correlation was taken from 'X-My-Custom-Correlation-Id', it is exposed with same header
        correlatorOptions.Emit = PropagationSettings.KeepIncomingHeaderName();
        correlatorOptions.Forward = PropagationSettings.KeepIncomingHeaderName();
        #endregion
    }

    public static void PropagateAs(CorrelatorOptions correlatorOptions)
    {
        #region config-propagate-as
        // no matter how we got Correlation ID, it is exposed as 'X-Correlation-Id'
        correlatorOptions.Emit = PropagationSettings.PropagateAs("X-Correlation-Id");
        correlatorOptions.Forward = PropagationSettings.PropagateAs("X-Correlation-Id");
        #endregion
    }

    public static void Cors(WebApplicationBuilder builder)
    {
        #region config-cors
        builder.Services.AddCors(options =>
        {
            options.AddDefaultPolicy(policy =>
                policy.WithExposedHeaders("X-Correlation-Id"));
        });
        #endregion
    }

    public static void LoggingScope(CorrelatorOptions correlatorOptions)
    {
        #region config-logging-scope
        // no logging scope
        correlatorOptions.LoggingScope = LoggingScopeSettings.NoScope;

        // logging scope with: Correlation = <Correlation ID>
        correlatorOptions.LoggingScope = LoggingScopeSettings.IncludeLoggingScope();

        // logging scope with custom scope: CorrelationId = <Correlation ID>
        correlatorOptions.LoggingScope = LoggingScopeSettings.IncludeLoggingScope("CorrelationId");
        #endregion
    }

    public static void Security(WebApplicationBuilder builder)
    {
        #region config-security
        builder.Services
            .AddDefaultCorrelator()
            .WithDefaultValidator();
        #endregion
    }
}
