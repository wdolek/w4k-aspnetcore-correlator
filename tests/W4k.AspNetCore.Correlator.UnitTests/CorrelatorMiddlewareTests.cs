using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using W4k.AspNetCore.Correlator.Context;
using W4k.AspNetCore.Correlator.Context.Types;
using W4k.AspNetCore.Correlator.Http;
using W4k.AspNetCore.Correlator.Options;

namespace W4k.AspNetCore.Correlator;

public class CorrelatorMiddlewareTests
{
    [Test]
    public async Task Invoke_WhenReplaceTraceIdentifierAndInfoLoggingDisabled_ExpectTraceIdentifierNotRead()
    {
        // arrange
        var correlationContext = new RequestCorrelationContext(CorrelationId.FromString("123"), HttpHeaders.CorrelationId);
        var scopeFactory = CreateScopeFactory(correlationContext);
        var options = new OptionsWrapper<CorrelatorOptions>(new CorrelatorOptions { ReplaceTraceIdentifier = true });
        var middleware = new CorrelatorMiddleware(
            _ => Task.CompletedTask,
            options,
            scopeFactory,
            Mock.Of<ICorrelationEmitter>().Object,
            NullLogger<CorrelatorMiddleware>.Instance);

        var httpContext = new DefaultHttpContext();
        var identifierFeature = new TrackingRequestIdentifierFeature("initial-trace-id");
        httpContext.Features.Set<IHttpRequestIdentifierFeature>(identifierFeature);

        // act
        await middleware.Invoke(httpContext);

        // assert
        await Assert.That(identifierFeature.GetterCallCount).IsEqualTo(0);
        await Assert.That(identifierFeature.StoredValue).IsEqualTo("123");
    }

    [Test]
    public async Task Invoke_WhenReplaceTraceIdentifierAndInfoLoggingEnabled_ExpectTraceIdentifierReadAndLogged()
    {
        // arrange
        var correlationContext = new RequestCorrelationContext(CorrelationId.FromString("123"), HttpHeaders.CorrelationId);
        var scopeFactory = CreateScopeFactory(correlationContext);
        var options = new OptionsWrapper<CorrelatorOptions>(new CorrelatorOptions { ReplaceTraceIdentifier = true });
        var logger = new RecordingLogger<CorrelatorMiddleware>(LogLevel.Information);
        var middleware = new CorrelatorMiddleware(
            _ => Task.CompletedTask,
            options,
            scopeFactory,
            Mock.Of<ICorrelationEmitter>().Object,
            logger);

        var httpContext = new DefaultHttpContext();
        var identifierFeature = new TrackingRequestIdentifierFeature("initial-trace-id");
        httpContext.Features.Set<IHttpRequestIdentifierFeature>(identifierFeature);

        // act
        await middleware.Invoke(httpContext);

        // assert
        await Assert.That(identifierFeature.GetterCallCount).IsEqualTo(1);
        await Assert.That(identifierFeature.StoredValue).IsEqualTo("123");
        await Assert.That(logger.Events).Contains(new EventId(103, "ReplacingTraceIdentifier"));
    }

    private static ICorrelationScopeFactory CreateScopeFactory(CorrelationContext correlationContext)
    {
        var contextFactory = Mock.Of<ICorrelationContextFactory>();
        contextFactory.CreateContext(Any<HttpContext>()).Returns(correlationContext);
        return new CorrelationContextContainer(contextFactory.Object);
    }

    private sealed class TrackingRequestIdentifierFeature : IHttpRequestIdentifierFeature
    {
        public TrackingRequestIdentifierFeature(string initialValue)
        {
            StoredValue = initialValue;
        }

        public int GetterCallCount { get; private set; }

        public string StoredValue { get; private set; }

        public string TraceIdentifier
        {
            get
            {
                GetterCallCount++;
                return StoredValue;
            }
            set => StoredValue = value;
        }
    }

    private sealed class RecordingLogger<T> : ILogger<T>
    {
        private readonly LogLevel _enabledLevel;

        public RecordingLogger(LogLevel enabledLevel)
        {
            _enabledLevel = enabledLevel;
        }

        public List<EventId> Events { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= _enabledLevel;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Events.Add(eventId);
        }
    }
}