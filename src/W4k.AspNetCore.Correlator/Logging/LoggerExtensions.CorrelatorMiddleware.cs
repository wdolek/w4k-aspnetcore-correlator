using Microsoft.Extensions.Logging;

namespace W4k.AspNetCore.Correlator.Logging;

internal static partial class LoggerExtensions
{
    [LoggerMessage(
        EventId = 101,
        Level = LogLevel.Debug,
        Message = "Correlated request started")]
    public static partial void CorrelatedRequestBegin(this ILogger logger);

    [LoggerMessage(
        EventId = 102,
        Level = LogLevel.Debug,
        Message = "Correlated request finished")]
    public static partial void CorrelatedRequestEnd(this ILogger logger);

    [LoggerMessage(
        EventId = 103,
        Level = LogLevel.Information,
        Message = "Replacing TraceIdentifier ({TraceIdentifier}) by correlation ID",
        SkipEnabledCheck = true)]
    public static partial void ReplacingTraceIdentifier(this ILogger logger, string traceIdentifier);

    [LoggerMessage(
        EventId = 104,
        Level = LogLevel.Warning,
        Message = "Invalid correlation ID received, rejecting request")]
    public static partial void RejectingInvalidCorrelation(this ILogger logger);
}