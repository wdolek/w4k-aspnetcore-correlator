using Microsoft.Extensions.Logging;
using W4k.AspNetCore.Correlator.Options;

namespace W4k.AspNetCore.Correlator.Logging;

internal static partial class LoggerExtensions
{
    [LoggerMessage(
        EventId = 202,
        Level = LogLevel.Warning,
        Message = "No correlation HTTP header received")]
    public static partial void NoCorrelationHeaderReceived(this ILogger logger);

    public static void CorrelationIdReceived(this ILogger logger, string header, string value)
    {
        if (!logger.IsEnabled(LogLevel.Information))
        {
            return;
        }

        var sanitizedValue = CorrelationIdValueSanitizer.Sanitize(value);
        LogCorrelationHeaderReceived(logger, header, sanitizedValue);
    }

    [LoggerMessage(
        EventId = 203,
        EventName = nameof(CorrelationIdReceived),
        Level = LogLevel.Information,
        Message = "Correlation ID received, header: {Header}, correlation: {CorrelationId}",
        SkipEnabledCheck = true)]
    private static partial void LogCorrelationHeaderReceived(ILogger logger, string header, string correlationId);

    [LoggerMessage(
        EventId = 204,
        Level = LogLevel.Warning,
        Message = $"Correlation ID factory not configured, {nameof(CorrelatorOptions)}.{nameof(CorrelatorOptions.Factory)}")]
    public static partial void NoCorrelationIdFactoryConfigured(this ILogger logger);

    [LoggerMessage(
        EventId = 205,
        Level = LogLevel.Information,
        Message = "Generating new correlation ID for request")]
    public static partial void GeneratingCorrelationId(this ILogger logger);

    [LoggerMessage(
        EventId = 206,
        Level = LogLevel.Warning,
        Message = "Correlation header ({Header}) value is invalid with: {Reason}")]
    public static partial void InvalidCorrelationValue(this ILogger logger, string header, string reason);

    [LoggerMessage(
        EventId = 207,
        Level = LogLevel.Information,
        Message = "Invalid correlation value received, generating new correlation ID")]
    public static partial void RegeneratingCorrelationId(this ILogger logger);

    [LoggerMessage(
        EventId = 208,
        Level = LogLevel.Warning,
        Message = "Correlation ID factory not configured, keeping request without correlation ID")]
    public static partial void NoCorrelationIdFactoryConfiguredForInvalidValue(this ILogger logger);
}