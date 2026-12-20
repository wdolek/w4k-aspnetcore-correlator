using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using W4k.AspNetCore.Correlator.Extensions.DependencyInjection;
using W4k.AspNetCore.Correlator.Validation;

// ReSharper disable once CheckNamespace
namespace W4k.AspNetCore.Correlator;

public class CorrelatorBuilderExtensionsTests
{
    [Test]
    public async Task WithDefaultValidator_WhenCalled_ExpectValidatorRegistered()
    {
        // arrange
        var services = new ServiceCollection();

        // act
        var builder = services.AddCorrelator();
        builder.WithDefaultValidator();

        // assert
        await Assert.That(services.Any(svc => svc.ServiceType == typeof(ICorrelationValidator))).IsTrue();
    }

    [Test]
    public void WithDefaultValidator_WhenValidatorAlreadyRegistered_ExpectThrow()
    {
        // arrange
        var services = new ServiceCollection();
        var builder = services
            .AddCorrelator()
            .WithDefaultValidator();

        // act + assert
        Assert.Throws<InvalidOperationException>(() => builder.WithDefaultValidator());
    }

    [Test]
    public async Task WithValidator_Generic_WhenCalled_ExpectValidatorRegisteredAsSingleton()
    {
        // arrange
        var services = new ServiceCollection();
        services.AddSingleton(new TestDependency());

        // act
        services
            .AddCorrelator()
            .WithValidator<TestValidator>();

        using var provider = services.BuildServiceProvider();
        var first = provider.GetRequiredService<ICorrelationValidator>();
        var second = provider.GetRequiredService<ICorrelationValidator>();

        // assert
        await Assert.That(first).IsTypeOf<TestValidator>();
        await Assert.That(second).IsSameReferenceAs(first);
    }

    [Test]
    public void WithValidator_Generic_WhenValidatorAlreadyRegistered_ExpectThrow()
    {
        // arrange
        var services = new ServiceCollection();
        var builder = services
            .AddCorrelator()
            .WithDefaultValidator();

        // act + assert
        Assert.Throws<InvalidOperationException>(() => builder.WithValidator<TestValidator>());
    }

    [Test]
    public void WithValidator_Generic_WhenBuilderIsNull_ExpectThrow()
    {
        ICorrelatorBuilder builder = null!;

        Assert.Throws<ArgumentNullException>(() => builder.WithValidator<TestValidator>());
    }

    [Test]
    public void WithValidator_Instance_WhenBuilderIsNull_ExpectThrow()
    {
        ICorrelatorBuilder builder = null!;

        Assert.Throws<ArgumentNullException>(() => builder.WithValidator(new CorrelationValuePatternValidator()));
    }

    private sealed class TestDependency;

    private sealed class TestValidator : ICorrelationValidator
    {
        public TestValidator(TestDependency dependency)
        {
            ArgumentNullException.ThrowIfNull(dependency);
        }

        public ValidationResult Validate(string? value) => ValidationResult.Valid;
    }
}
