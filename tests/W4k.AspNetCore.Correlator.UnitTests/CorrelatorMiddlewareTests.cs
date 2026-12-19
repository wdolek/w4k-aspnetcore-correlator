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
using W4k.AspNetCore.Correlator.Validation;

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

    [Test]
    public async Task Invoke_WhenEmitEnabledWithValue_ExpectCachedCallbackAndEmittedHeader()
    {
        // arrange
        var correlationContext = new RequestCorrelationContext(CorrelationId.FromString("123"), HttpHeaders.CorrelationId);
        var scopeFactory = CreateScopeFactory(correlationContext);
        var options = new OptionsWrapper<CorrelatorOptions>(new CorrelatorOptions
        {
            Emit = PropagationSettings.KeepIncomingHeaderName(),
        });
        var emitter = new CorrelationEmitter(options, NullLogger<CorrelationEmitter>.Instance);
        var middleware = new CorrelatorMiddleware(
            _ => Task.CompletedTask,
            options,
            scopeFactory,
            emitter,
            NullLogger<CorrelatorMiddleware>.Instance);

        var (httpContext1, responseFeature1) = CreateHttpContextWithTrackingResponse();
        var (httpContext2, responseFeature2) = CreateHttpContextWithTrackingResponse();

        // act
        await middleware.Invoke(httpContext1);
        await middleware.Invoke(httpContext2);

        // assert
        await Assert.That(responseFeature1.OnStartingRegistrations).HasSingleItem();
        await Assert.That(responseFeature2.OnStartingRegistrations).HasSingleItem();

        var reg1 = responseFeature1.OnStartingRegistrations[0];
        var reg2 = responseFeature2.OnStartingRegistrations[0];
        await Assert.That(reg2.Callback).IsSameReferenceAs(reg1.Callback);

        await reg1.Callback(reg1.State);
        await Assert.That(httpContext1.Response.Headers[HttpHeaders.CorrelationId].ToString()).IsEqualTo("123");
    }

    [Test]
    [MethodDataSource(nameof(GenerateEmptyCorrelationContexts))]
    public async Task Invoke_WhenEmitEnabledWithDefaultEmitterAndEmptyCorrelation_ExpectOnStartingNotRegistered(
        CorrelationContext correlationContext)
    {
        // arrange
        var scopeFactory = CreateScopeFactory(correlationContext);
        var options = new OptionsWrapper<CorrelatorOptions>(new CorrelatorOptions
        {
            Emit = PropagationSettings.KeepIncomingHeaderName(),
        });
        var emitter = new CorrelationEmitter(options, NullLogger<CorrelationEmitter>.Instance);
        var middleware = new CorrelatorMiddleware(
            _ => Task.CompletedTask,
            options,
            scopeFactory,
            emitter,
            NullLogger<CorrelatorMiddleware>.Instance);

        var (httpContext, responseFeature) = CreateHttpContextWithTrackingResponse();

        // act
        await middleware.Invoke(httpContext);

        // assert
        await Assert.That(responseFeature.OnStartingRegistrations).IsEmpty();
    }

    [Test]
    public async Task Invoke_WhenEmitEnabledWithCustomEmitterAndEmptyCorrelation_ExpectOnStartingRegisteredAndInvoked()
    {
        // arrange
        var correlationContext = EmptyCorrelationContext.Instance;
        var scopeFactory = CreateScopeFactory(correlationContext);
        var options = new OptionsWrapper<CorrelatorOptions>(new CorrelatorOptions
        {
            Emit = PropagationSettings.KeepIncomingHeaderName(),
        });
        var emitterMock = Mock.Of<ICorrelationEmitter>();
        emitterMock.Emit(Any<HttpContext>(), Any<CorrelationContext>()).Returns(() => Task.CompletedTask);

        var middleware = new CorrelatorMiddleware(
            _ => Task.CompletedTask,
            options,
            scopeFactory,
            emitterMock.Object,
            NullLogger<CorrelatorMiddleware>.Instance);

        var (httpContext, responseFeature) = CreateHttpContextWithTrackingResponse();

        // act
        await middleware.Invoke(httpContext);

        // assert
        await Assert.That(responseFeature.OnStartingRegistrations).HasSingleItem();
        var reg = responseFeature.OnStartingRegistrations[0];
        await reg.Callback(reg.State);
        emitterMock.Emit(httpContext, correlationContext).WasCalled(Times.Once);
    }

    public static IEnumerable<object[]> GenerateEmptyCorrelationContexts()
    {
        yield return new object[] { EmptyCorrelationContext.Instance };
        yield return new object[] { new InvalidCorrelationContext(HttpHeaders.CorrelationId, ValidationResult.Invalid("invalid")) };
    }

    private static ICorrelationScopeFactory CreateScopeFactory(CorrelationContext correlationContext)
    {
        var contextFactory = Mock.Of<ICorrelationContextFactory>();
        contextFactory.CreateContext(Any<HttpContext>()).Returns(correlationContext);
        return new CorrelationContextContainer(contextFactory.Object);
    }

    private static (DefaultHttpContext HttpContext, TrackingHttpResponseFeature ResponseFeature) CreateHttpContextWithTrackingResponse()
    {
        var httpContext = new DefaultHttpContext();
        var responseFeature = new TrackingHttpResponseFeature();
        httpContext.Features.Set<IHttpResponseFeature>(responseFeature);
        return (httpContext, responseFeature);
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

    private sealed class TrackingHttpResponseFeature : HttpResponseFeature
    {
        public List<(Func<object, Task> Callback, object State)> OnStartingRegistrations { get; } = [];

        public override void OnStarting(Func<object, Task> callback, object state) =>
            OnStartingRegistrations.Add((callback, state));
    }
}