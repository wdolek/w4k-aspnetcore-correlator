using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace W4k.AspNetCore.Correlator.Logging;

public class LoggerExtensionsTests
{
    [Test]
    public async Task CorrelationIdReceived_WhenInformationEnabled_ExpectSingleIsEnabledCheckAndSanitizedMessage()
    {
        // arrange
        var logger = new CountingLogger(LogLevel.Information);

        // act
        logger.CorrelationIdReceived("X-Correlation-Id", "abc<1>");

        // assert
        await Assert.That(logger.IsEnabledCallCount).IsEqualTo(1);
        await Assert.That(logger.Entries).HasSingleItem();
        await Assert.That(logger.Entries[0].LogLevel).IsEqualTo(LogLevel.Information);
        await Assert.That(logger.Entries[0].EventId).IsEqualTo(new EventId(203, "CorrelationIdReceived"));
        await Assert.That(logger.Entries[0].Message).Contains("abc*1*");
    }

    [Test]
    public async Task CorrelationIdReceived_WhenInformationDisabled_ExpectSingleIsEnabledCheckAndNoLog()
    {
        // arrange
        var logger = new CountingLogger(LogLevel.Warning);

        // act
        logger.CorrelationIdReceived("X-Correlation-Id", "abc<1>");

        // assert
        await Assert.That(logger.IsEnabledCallCount).IsEqualTo(1);
        await Assert.That(logger.Entries).IsEmpty();
    }

    private sealed class CountingLogger : ILogger
    {
        private readonly LogLevel _minimumLevel;

        public CountingLogger(LogLevel minimumLevel)
        {
            _minimumLevel = minimumLevel;
        }

        public int IsEnabledCallCount { get; private set; }

        public List<(LogLevel LogLevel, EventId EventId, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel)
        {
            IsEnabledCallCount++;
            return logLevel >= _minimumLevel;
        }

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Entries.Add((logLevel, eventId, formatter(state, exception)));
        }
    }
}