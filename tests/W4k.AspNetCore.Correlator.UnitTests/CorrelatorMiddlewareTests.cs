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
    public async Task Invoke_WhenLoggingScopeEnabledAndAsyncNext_ExpectLoggingScopeDisposedBeforeCorrelationScope()
    {
        // arrange
        var trace = new List<string>();
        var correlationContext = new RequestCorrelationContext(CorrelationId.FromString("123"), HttpHeaders.CorrelationId);
        var contextFactory = Mock.Of<ICorrelationContextFactory>();
        contextFactory.CreateContext(Any<HttpContext>()).Returns(correlationContext);
        var container = new CorrelationContextContainer(contextFactory.Object);

        CorrelationContext? contextDuringLoggingScopeDispose = null;
        CorrelationContext? contextDuringEndLog = null;
        var logger = new RecordingLogger<CorrelatorMiddleware>(
            LogLevel.Debug,
            onLog: eventId =>
            {
                if (eventId.Id == 101)
                {
                    trace.Add("begin");
                }
                else if (eventId.Id == 102)
                {
                    contextDuringEndLog = container.CorrelationContext;
                    trace.Add("end");
                }
            },
            onScopeBegin: _ => trace.Add("scope-begin"),
            onScopeDispose: () =>
            {
                contextDuringLoggingScopeDispose = container.CorrelationContext;
                trace.Add("scope-dispose");
            });

        var options = new OptionsWrapper<CorrelatorOptions>(new CorrelatorOptions
        {
            LoggingScope = LoggingScopeSettings.IncludeLoggingScope(),
        });

        var middleware = new CorrelatorMiddleware(
            async _ =>
            {
                trace.Add("next-before-yield");
                await Task.Yield();
                trace.Add("next-after-yield");
            },
            options,
            container,
            Mock.Of<ICorrelationEmitter>().Object,
            logger);

        var httpContext = new DefaultHttpContext();

        // act
        await middleware.Invoke(httpContext);

        // assert
        await Assert.That(logger.ScopeStates).HasSingleItem();
        await Assert.That(logger.ScopeStates[0].ToString()).IsEqualTo("Correlation:123");
        await Assert.That(contextDuringLoggingScopeDispose).IsSameReferenceAs(correlationContext);
        await Assert.That(contextDuringEndLog).IsSameReferenceAs(EmptyCorrelationContext.Instance);
        await Assert.That(container.CorrelationContext).IsSameReferenceAs(EmptyCorrelationContext.Instance);
        await Assert.That(trace).IsEquivalentTo(["begin", "scope-begin", "next-before-yield", "next-after-yield", "scope-dispose", "end"]);
    }

    [Test]
    public async Task Invoke_WhenRejectPolicyAndInvalidContext_Expect400AndNextNotCalled()
    {
        // arrange
        var invalidContext = new InvalidCorrelationContext(
            HttpHeaders.CorrelationId,
            ValidationResult.Invalid("invalid"));
        var contextFactory = Mock.Of<ICorrelationContextFactory>();
        contextFactory.CreateContext(Any<HttpContext>()).Returns(invalidContext);
        var container = new CorrelationContextContainer(contextFactory.Object);

        var logger = new RecordingLogger<CorrelatorMiddleware>(LogLevel.Debug);
        var options = new OptionsWrapper<CorrelatorOptions>(new CorrelatorOptions
        {
            InvalidValuePolicy = InvalidCorrelationPolicy.Reject,
            Emit = PropagationSettings.KeepIncomingHeaderName(),
            ReplaceTraceIdentifier = true,
            LoggingScope = LoggingScopeSettings.IncludeLoggingScope(),
        });

        var nextCalled = false;
        var middleware = new CorrelatorMiddleware(
            _ =>
            {
                nextCalled = true;
                return Task.CompletedTask;
            },
            options,
            container,
            Mock.Of<ICorrelationEmitter>().Object,
            logger);

        var (httpContext, responseFeature) = CreateHttpContextWithTrackingResponse();
        var identifierFeature = new TrackingRequestIdentifierFeature("initial-trace-id");
        httpContext.Features.Set<IHttpRequestIdentifierFeature>(identifierFeature);

        // act
        await middleware.Invoke(httpContext);

        // assert
        await Assert.That(nextCalled).IsFalse();
        await Assert.That(httpContext.Response.StatusCode).IsEqualTo(StatusCodes.Status400BadRequest);
        await Assert.That(responseFeature.OnStartingRegistrations).IsEmpty();
        await Assert.That(identifierFeature.GetterCallCount).IsEqualTo(0);
        await Assert.That(identifierFeature.StoredValue).IsEqualTo("initial-trace-id");
        await Assert.That(logger.ScopeStates).IsEmpty();
        await Assert.That(container.CorrelationContext).IsSameReferenceAs(EmptyCorrelationContext.Instance);
        await Assert.That(logger.Events).IsEquivalentTo(
        [
            new EventId(101, "CorrelatedRequestBegin"),
            new EventId(104, "RejectingInvalidCorrelation"),
            new EventId(102, "CorrelatedRequestEnd"),
        ]);
    }

    [Test]
    public async Task Invoke_WhenAsyncNextThrowsWithLoggingScope_ExpectScopesDisposedInOrderAndNoEndLog()
    {
        // arrange
        var trace = new List<string>();
        var correlationContext = new RequestCorrelationContext(CorrelationId.FromString("123"), HttpHeaders.CorrelationId);
        var contextFactory = Mock.Of<ICorrelationContextFactory>();
        contextFactory.CreateContext(Any<HttpContext>()).Returns(correlationContext);
        var container = new CorrelationContextContainer(contextFactory.Object);

        CorrelationContext? contextDuringLoggingScopeDispose = null;
        var logger = new RecordingLogger<CorrelatorMiddleware>(
            LogLevel.Debug,
            onScopeBegin: _ => trace.Add("scope-begin"),
            onScopeDispose: () =>
            {
                contextDuringLoggingScopeDispose = container.CorrelationContext;
                trace.Add("scope-dispose");
            });

        var options = new OptionsWrapper<CorrelatorOptions>(new CorrelatorOptions
        {
            LoggingScope = LoggingScopeSettings.IncludeLoggingScope(),
        });

        var middleware = new CorrelatorMiddleware(
            async _ =>
            {
                trace.Add("next-before-yield");
                await Task.Yield();
                throw new InvalidOperationException("boom");
            },
            options,
            container,
            Mock.Of<ICorrelationEmitter>().Object,
            logger);

        var httpContext = new DefaultHttpContext();

        // act & assert
        await Assert.ThrowsAsync<InvalidOperationException>(() => middleware.Invoke(httpContext));
        await Assert.That(contextDuringLoggingScopeDispose).IsSameReferenceAs(correlationContext);
        await Assert.That(container.CorrelationContext).IsSameReferenceAs(EmptyCorrelationContext.Instance);
        await Assert.That(trace).IsEquivalentTo(["scope-begin", "next-before-yield", "scope-dispose"]);
        await Assert.That(logger.Events).DoesNotContain(new EventId(102, "CorrelatedRequestEnd"));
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
        private readonly Action<EventId>? _onLog;
        private readonly Action<object>? _onScopeBegin;
        private readonly Action? _onScopeDispose;

        public RecordingLogger(
            LogLevel enabledLevel,
            Action<EventId>? onLog = null,
            Action<object>? onScopeBegin = null,
            Action? onScopeDispose = null)
        {
            _enabledLevel = enabledLevel;
            _onLog = onLog;
            _onScopeBegin = onScopeBegin;
            _onScopeDispose = onScopeDispose;
        }

        public List<EventId> Events { get; } = [];

        public List<object> ScopeStates { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
        {
            ScopeStates.Add(state);
            _onScopeBegin?.Invoke(state);
            return _onScopeDispose is null ? null : new CallbackDisposable(_onScopeDispose);
        }

        public bool IsEnabled(LogLevel logLevel) => logLevel >= _enabledLevel;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Events.Add(eventId);
            _onLog?.Invoke(eventId);
        }

        private sealed class CallbackDisposable : IDisposable
        {
            private readonly Action _onDispose;

            public CallbackDisposable(Action onDispose) => _onDispose = onDispose;

            public void Dispose() => _onDispose();
        }
    }

    private sealed class TrackingHttpResponseFeature : HttpResponseFeature
    {
        public List<(Func<object, Task> Callback, object State)> OnStartingRegistrations { get; } = [];

        public override void OnStarting(Func<object, Task> callback, object state) =>
            OnStartingRegistrations.Add((callback, state));
    }
}