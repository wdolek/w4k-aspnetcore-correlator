using Microsoft.Extensions.Logging;

namespace W4k.AspNetCore.Correlator.Logging;

internal static partial class LoggerExtensions
{
    [LoggerMessage(
        EventId = 301,
        Level = LogLevel.Debug,
        Message = "Writing correlation ID to response headers")]
    public static partial void WritingCorrelatedResponse(this ILogger logger);
}