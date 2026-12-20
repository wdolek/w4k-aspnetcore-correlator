using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using W4k.AspNetCore.Correlator.Context;
using W4k.AspNetCore.Correlator.Context.Types;
using W4k.AspNetCore.Correlator.Extensions.DependencyInjection;
using W4k.AspNetCore.Correlator.Http;
using W4k.AspNetCore.Correlator.Validation;

namespace W4k.AspNetCore.Correlator.DocsSnippets.Snippets;

internal static class RegistrationSnippets
{
    public static void CustomChain(string[] args)
    {
        #region registration-custom-chain
        var builder = WebApplication.CreateBuilder(args);

        builder.Services
            .AddCorrelator()
            .WithCorrelationContextFactory<MyLittleCorrelationContextFactory>()
            .WithCorrelationEmitter<MyLittleCorrelationEmitter>();
        #endregion
    }

    public static void Simple(WebApplicationBuilder builder)
    {
        #region registration-simple
        builder.Services.AddDefaultCorrelator();

        // or
        builder.Services.AddDefaultCorrelator(options => { /* */ });
        #endregion
    }

    public static void Builder(WebApplicationBuilder builder)
    {
        #region registration-builder
        ICorrelatorBuilder correlationBuilder = builder.Services.AddCorrelator();

        // or
        correlationBuilder = builder.Services.AddCorrelator(options => { /* */ });
        #endregion
    }

    public static void Components(ICorrelatorBuilder correlationBuilder)
    {
        #region registration-components
        // correlation context factory
        correlationBuilder.WithDefaultCorrelationContextFactory(); // default implementation
        correlationBuilder.WithCorrelationContextFactory<MyLittleCorrelationContextFactory>(); // type registration

        // correlation emitter
        correlationBuilder.WithDefaultCorrelationEmitter(); // default implementation
        correlationBuilder.WithCorrelationEmitter<MyLittleCorrelationEmitter>(); // type registration
        #endregion
    }

    public static void Validator(ICorrelatorBuilder correlationBuilder)
    {
        #region registration-validator
        // shipped default validator: non-empty value, max 80 characters,
        // characters safe for logging only
        correlationBuilder.WithDefaultValidator();

        // length-only validator
        correlationBuilder.WithValidator(new CorrelationValueLengthValidator(64));
        #endregion
    }

    private sealed class MyLittleCorrelationContextFactory : ICorrelationContextFactory
    {
        public CorrelationContext CreateContext(HttpContext httpContext) => EmptyCorrelationContext.Instance;
    }

    private sealed class MyLittleCorrelationEmitter : ICorrelationEmitter
    {
        public Task Emit(HttpContext httpContext, CorrelationContext correlationContext) => Task.CompletedTask;
    }
}
