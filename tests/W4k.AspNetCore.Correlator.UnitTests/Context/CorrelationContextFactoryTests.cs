using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using W4k.AspNetCore.Correlator.Context.Types;
using W4k.AspNetCore.Correlator.Http;
using W4k.AspNetCore.Correlator.Options;
using W4k.AspNetCore.Correlator.Validation;

namespace W4k.AspNetCore.Correlator.Context;

public class CorrelationContextFactoryTests
{
    private const string CustomHeader = "X-Custom-Request-Id";

    private readonly CorrelatorOptions _baseOptions;
    private readonly NullLogger<CorrelationContextFactory> _logger;

    public CorrelationContextFactoryTests()
    {
        _baseOptions = new CorrelatorOptions();

        _baseOptions.ReadFrom.Clear();
        _baseOptions.ReadFrom.Add(HttpHeaders.CorrelationId);
        _baseOptions.ReadFrom.Add(CustomHeader);

        _logger = new NullLogger<CorrelationContextFactory>();
    }

    [Test]
    [MethodDataSource(nameof(GenerateKnownHeaderNames))]
    public async Task CreateContext_WhenIncomingHeaderPresent_ExpectRequestCorrelationContext(string incomingHeader)
    {
        // arrange
        var correlationId = "123";
        var httpContext = new DefaultHttpContext
        {
            Request =
            {
                Headers =
                {
                    [incomingHeader] = correlationId,
                }
            }
        };

        // act
        var factory = new CorrelationContextFactory(new OptionsWrapper<CorrelatorOptions>(_baseOptions), _logger);
        var correlationContext = factory.CreateContext(httpContext);

        // assert
        var requestCorrelationContext = await Assert.That(correlationContext).IsTypeOf<RequestCorrelationContext>();
        await Assert.That(correlationContext.CorrelationId.Value).IsEqualTo(correlationId);
        await Assert.That(requestCorrelationContext!.Header).IsEqualTo(incomingHeader);
    }

    [Test]
    public async Task CreateContext_WhenGeneratingCorrelation_ExpectGeneratedCorrelationContext()
    {
        // arrange
        var correlationId = "123";
        var httpContext = new DefaultHttpContext();

        _baseOptions.Factory = _ => CorrelationId.FromString(correlationId);

        // act
        var factory = new CorrelationContextFactory(new OptionsWrapper<CorrelatorOptions>(_baseOptions), _logger);
        var correlationContext = factory.CreateContext(httpContext);

        // assert
        await Assert.That(correlationContext).IsTypeOf<GeneratedCorrelationContext>();
        await Assert.That(correlationContext.CorrelationId.Value).IsEqualTo(correlationId);
    }

    [Test]
    public async Task CreateContext_WhenNoFactory_ExpectEmptyCorrelationContext()
    {
        // arrange
        var httpContext = new DefaultHttpContext();

        _baseOptions.Factory = null;

        // act
        var factory = new CorrelationContextFactory(new OptionsWrapper<CorrelatorOptions>(_baseOptions), _logger);
        var correlationContext = factory.CreateContext(httpContext);

        // assert
        await Assert.That(correlationContext).IsTypeOf<EmptyCorrelationContext>();
        await Assert.That(correlationContext.CorrelationId.IsEmpty).IsTrue();
    }

    [Test]
    public async Task CreateContext_WhenValidValue_ExpectRequestCorrelationContext()
    {
        // arrange
        var correlationId = "valid_correlation";
        var httpContext = new DefaultHttpContext
        {
            Request =
            {
                Headers =
                {
                    [HttpHeaders.CorrelationId] = correlationId,
                }
            }
        };

        var validationResult = ValidationResult.Valid;
        var validator = Mock.Of<ICorrelationValidator>();

        validator
            .Validate(correlationId)
            .Returns(validationResult);

        // act
        var factory = new CorrelationContextFactory(
            new OptionsWrapper<CorrelatorOptions>(_baseOptions),
            validator.Object,
            _logger);

        var correlationContext = factory.CreateContext(httpContext);

        // assert
        await Assert.That(correlationContext).IsTypeOf<RequestCorrelationContext>();
        await Assert.That(correlationContext.CorrelationId.Value).IsEqualTo(correlationId);
    }

    [Test]
    public async Task CreateContext_WhenInvalidValue_ExpectInvalidCorrelationContext()
    {
        // arrange
        var correlationId = "invalid_correlation";
        var httpContext = new DefaultHttpContext
        {
            Request =
            {
                Headers =
                {
                    [HttpHeaders.CorrelationId] = correlationId,
                }
            }
        };

        var validationResult = ValidationResult.Invalid("invalid");
        var validator = Mock.Of<ICorrelationValidator>();

        validator
            .Validate(correlationId)
            .Returns(validationResult);

        // act
        var factory = new CorrelationContextFactory(
            new OptionsWrapper<CorrelatorOptions>(_baseOptions),
            validator.Object,
            _logger);

        var correlationContext = factory.CreateContext(httpContext);

        // assert
        var invalidCorrelationContext = await Assert.That(correlationContext).IsTypeOf<InvalidCorrelationContext>();
        await Assert.That(correlationContext.CorrelationId.IsEmpty).IsTrue();
        await Assert.That(invalidCorrelationContext!.Header).IsEqualTo(HttpHeaders.CorrelationId);
        await Assert.That(validationResult).IsEqualTo(invalidCorrelationContext.ValidationResult);
    }

    [Test]
    public async Task CreateContext_WhenInvalidValueAndGenerateNewPolicy_ExpectRegeneratedCorrelationContext()
    {
        // arrange
        var correlationId = "123";
        var httpContext = new DefaultHttpContext
        {
            Request =
            {
                Headers =
                {
                    [HttpHeaders.CorrelationId] = "invalid_correlation",
                }
            }
        };

        _baseOptions.InvalidValuePolicy = InvalidCorrelationPolicy.GenerateNew;
        _baseOptions.Factory = _ => CorrelationId.FromString(correlationId);

        var validationResult = ValidationResult.Invalid("invalid");
        var validator = Mock.Of<ICorrelationValidator>();

        validator
            .Validate("invalid_correlation")
            .Returns(validationResult);

        // act
        var factory = new CorrelationContextFactory(
            new OptionsWrapper<CorrelatorOptions>(_baseOptions),
            validator.Object,
            _logger);
        var correlationContext = factory.CreateContext(httpContext);

        // assert
        var regeneratedCorrelationContext = await Assert.That(correlationContext).IsTypeOf<RegeneratedCorrelationContext>();
        await Assert.That(correlationContext.CorrelationId.Value).IsEqualTo(correlationId);
        await Assert.That(regeneratedCorrelationContext!.Header).IsEqualTo(HttpHeaders.CorrelationId);
        await Assert.That(validationResult).IsEqualTo(regeneratedCorrelationContext.ValidationResult);
    }

    [Test]
    public async Task CreateContext_WhenInvalidValueAndGenerateNewPolicyWithoutFactory_ExpectInvalidCorrelationContext()
    {
        // arrange
        var httpContext = new DefaultHttpContext
        {
            Request =
            {
                Headers =
                {
                    [HttpHeaders.CorrelationId] = "invalid_correlation",
                }
            }
        };

        _baseOptions.InvalidValuePolicy = InvalidCorrelationPolicy.GenerateNew;
        _baseOptions.Factory = null;

        var validator = Mock.Of<ICorrelationValidator>();

        validator
            .Validate("invalid_correlation")
            .Returns(ValidationResult.Invalid("invalid"));

        // act
        var factory = new CorrelationContextFactory(
            new OptionsWrapper<CorrelatorOptions>(_baseOptions),
            validator.Object,
            _logger);
        var correlationContext = factory.CreateContext(httpContext);

        // assert
        await Assert.That(correlationContext).IsTypeOf<InvalidCorrelationContext>();
        await Assert.That(correlationContext.CorrelationId.IsEmpty).IsTrue();
    }

    [Test]
    public async Task CreateContext_WhenInvalidValueAndKeepEmptyPolicy_ExpectInvalidCorrelationContext()
    {
        // arrange
        var httpContext = new DefaultHttpContext
        {
            Request =
            {
                Headers =
                {
                    [HttpHeaders.CorrelationId] = "invalid_correlation",
                }
            }
        };

        _baseOptions.InvalidValuePolicy = InvalidCorrelationPolicy.KeepEmpty;
        _baseOptions.Factory = _ => CorrelationId.FromString("123");

        var validator = Mock.Of<ICorrelationValidator>();

        validator
            .Validate("invalid_correlation")
            .Returns(ValidationResult.Invalid("invalid"));

        // act
        var factory = new CorrelationContextFactory(
            new OptionsWrapper<CorrelatorOptions>(_baseOptions),
            validator.Object,
            _logger);
        var correlationContext = factory.CreateContext(httpContext);

        // assert
        await Assert.That(correlationContext).IsTypeOf<InvalidCorrelationContext>();
        await Assert.That(correlationContext.CorrelationId.IsEmpty).IsTrue();
    }

    [Test]
    public async Task CreateContext_WhenUnknownCorrelationHeader_ExpectEmptyCorrelationContext()
    {
        // arrange
        var httpContext = new DefaultHttpContext
        {
            Request =
            {
                Headers =
                {
                    ["X-Yet-Another-Custom-Request-Id"] = "123",
                }
            }
        };

        _baseOptions.Factory = null;

        // act
        var factory = new CorrelationContextFactory(new OptionsWrapper<CorrelatorOptions>(_baseOptions), _logger);
        var correlationContext = factory.CreateContext(httpContext);

        // assert
        await Assert.That(correlationContext).IsTypeOf<EmptyCorrelationContext>();
        await Assert.That(correlationContext.CorrelationId.IsEmpty).IsTrue();
    }

    [Test]
    public async Task CreateContext_WhenReadFromMutatedAfterConstruction_ExpectSnapshotUsed()
    {
        // arrange
        var correlationId = "123";
        var factory = new CorrelationContextFactory(new OptionsWrapper<CorrelatorOptions>(_baseOptions), _logger);

        _baseOptions.ReadFrom.Clear();
        _baseOptions.ReadFrom.Add("X-Mutated-Header");
        _baseOptions.Factory = null;

        var httpContext = new DefaultHttpContext
        {
            Request =
            {
                Headers =
                {
                    [HttpHeaders.CorrelationId] = correlationId,
                }
            }
        };

        // act
        var correlationContext = factory.CreateContext(httpContext);

        // assert
        var requestCorrelationContext = await Assert.That(correlationContext).IsTypeOf<RequestCorrelationContext>();
        await Assert.That(correlationContext.CorrelationId.Value).IsEqualTo(correlationId);
        await Assert.That(requestCorrelationContext!.Header).IsEqualTo(HttpHeaders.CorrelationId);
    }

    public static IEnumerable<object[]> GenerateKnownHeaderNames()
    {
        yield return new object[] { HttpHeaders.CorrelationId };
        yield return new object[] { CustomHeader };
    }
}