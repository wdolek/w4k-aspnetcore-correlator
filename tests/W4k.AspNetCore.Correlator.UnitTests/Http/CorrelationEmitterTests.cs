using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using W4k.AspNetCore.Correlator.Context;
using W4k.AspNetCore.Correlator.Context.Types;
using W4k.AspNetCore.Correlator.Options;
using W4k.AspNetCore.Correlator.Validation;

namespace W4k.AspNetCore.Correlator.Http;

public class CorrelationEmitterTests
{
    private readonly NullLogger<CorrelationEmitter> _logger;

    public CorrelationEmitterTests()
    {
        _logger = new NullLogger<CorrelationEmitter>();
    }

    [Test]
    public async Task Emits_WhenKeepingIncomingHeader_ExpectCorrelationIdEmittedWithIncomingHeader()
    {
        // arrange
        var headerName = HttpHeaders.CorrelationId;

        var options = CreateEmitOptions(PropagationSettings.KeepIncomingHeaderName());

        var httpContext = new DefaultHttpContext();
        var correlationContext = new RequestCorrelationContext(
            CorrelationId.FromString("123"),
            headerName);

        // act
        var emitter = new CorrelationEmitter(options, _logger);
        await emitter.Emit(httpContext, correlationContext);

        // assert
        await Assert.That(httpContext.Response.Headers).ContainsKey(headerName);
        await Assert.That(httpContext.Response.Headers[headerName].ToString()).IsEqualTo("123");
    }

    [Test]
    public async Task Emits_WhenKeepingIncomingHeaderButCorrelationIdGenerated_ExpectCorrelationIdEmittedWithPredefinedHeader()
    {
        // arrange
        var headerName = "X-Incoming-Request-Id";

        var options = CreateEmitOptions(PropagationSettings.KeepIncomingHeaderName(headerName));

        var httpContext = new DefaultHttpContext();
        var correlationContext = new GeneratedCorrelationContext(CorrelationId.FromString("123"));

        // act
        var emitter = new CorrelationEmitter(options, _logger);
        await emitter.Emit(httpContext, correlationContext);

        // assert
        await Assert.That(httpContext.Response.Headers).ContainsKey(headerName);
        await Assert.That(httpContext.Response.Headers[headerName].ToString()).IsEqualTo("123");
    }

    [Test]
    public async Task Emits_WhenEmmitingUsingCustomHeader_ExpectCorrelationIdEmittedWithPredefinedHeader()
    {
        // arrange
        var incomingHeader = HttpHeaders.AspNetRequestId;
        var outgoingHeader = "X-Le-Custom-Request-Id";

        var options = CreateEmitOptions(PropagationSettings.PropagateAs(outgoingHeader));

        var httpContext = new DefaultHttpContext();
        var correlationContext = new RequestCorrelationContext(
            CorrelationId.FromString("123"),
            incomingHeader);

        // act
        var emitter = new CorrelationEmitter(options, _logger);
        await emitter.Emit(httpContext, correlationContext);

        // assert
        await Assert.That(httpContext.Response.Headers).ContainsKey(outgoingHeader);
        await Assert.That(httpContext.Response.Headers[outgoingHeader].ToString()).IsEqualTo("123");
    }

    [Test]
    public async Task Emits_WhenKeepingIncomingHeaderButCorrelationIdRegenerated_ExpectCorrelationIdEmittedWithIncomingHeader()
    {
        // arrange
        var incomingHeader = "X-Incoming-Request-Id";

        var options = CreateEmitOptions(PropagationSettings.KeepIncomingHeaderName());

        var httpContext = new DefaultHttpContext();
        var correlationContext = new RegeneratedCorrelationContext(
            CorrelationId.FromString("123"),
            incomingHeader,
            ValidationResult.Invalid("invalid"));

        // act
        var emitter = new CorrelationEmitter(options, _logger);
        await emitter.Emit(httpContext, correlationContext);

        // assert
        await Assert.That(httpContext.Response.Headers).ContainsKey(incomingHeader);
        await Assert.That(httpContext.Response.Headers[incomingHeader].ToString()).IsEqualTo("123");
    }

    [Test]
    public async Task Emits_WhenNoEmit_ExpectNoCorrelationIdEmitted()
    {
        // arrange
        var incomingHeader = HttpHeaders.AspNetRequestId;

        var options = CreateEmitOptions(PropagationSettings.NoPropagation);

        var httpContext = new DefaultHttpContext();
        var correlationContext = new RequestCorrelationContext(
            CorrelationId.FromString("123"),
            incomingHeader);

        // act
        var emitter = new CorrelationEmitter(options, _logger);
        await emitter.Emit(httpContext, correlationContext);

        // assert
        await Assert.That(httpContext.Response.Headers).DoesNotContainKey(incomingHeader);
    }

    [Test]
    public async Task Emits_WhenResponseHeaderAlreadySet_ExpectExistingHeaderPreserved()
    {
        // arrange
        var headerName = HttpHeaders.CorrelationId;
        var options = CreateEmitOptions(PropagationSettings.KeepIncomingHeaderName());

        var httpContext = new DefaultHttpContext();
        httpContext.Response.Headers[headerName] = "app-value";

        var correlationContext = new RequestCorrelationContext(
            CorrelationId.FromString("123"),
            headerName);

        // act
        var emitter = new CorrelationEmitter(options, _logger);
        await emitter.Emit(httpContext, correlationContext);

        // assert
        await Assert.That(httpContext.Response.Headers[headerName]).HasSingleItem();
        await Assert.That(httpContext.Response.Headers[headerName].ToString()).IsEqualTo("app-value");
    }

    [Test]
    [MethodDataSource(nameof(GenerateEmptyCorrelationCases))]
    public async Task Emits_WhenCorrelationIdIsEmpty_ExpectNoHeaderEmitted(
        PropagationSettings emitSettings,
        CorrelationContext correlationContext)
    {
        // arrange
        var options = CreateEmitOptions(emitSettings);
        var httpContext = new DefaultHttpContext();

        // act
        var emitter = new CorrelationEmitter(options, _logger);
        await emitter.Emit(httpContext, correlationContext);

        // assert
        await Assert.That(httpContext.Response.Headers).IsEmpty();
    }

    public static IEnumerable<object[]> GenerateEmptyCorrelationCases()
    {
        var invalidContext = new InvalidCorrelationContext(
            HttpHeaders.CorrelationId,
            ValidationResult.Invalid("invalid"));

        yield return new object[] { PropagationSettings.PropagateAs(HttpHeaders.CorrelationId), EmptyCorrelationContext.Instance };
        yield return new object[] { PropagationSettings.PropagateAs(HttpHeaders.CorrelationId), invalidContext };
        yield return new object[] { PropagationSettings.KeepIncomingHeaderName(), EmptyCorrelationContext.Instance };
        yield return new object[] { PropagationSettings.KeepIncomingHeaderName(), invalidContext };
    }

    private static IOptions<CorrelatorOptions> CreateEmitOptions(PropagationSettings emitSettings)
    {
        var options = new CorrelatorOptions
        {
            Emit = emitSettings
        };

        return new OptionsWrapper<CorrelatorOptions>(options);
    }
}