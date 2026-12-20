using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using W4k.AspNetCore.Correlator.Http;
using W4k.AspNetCore.Correlator.Options;
using W4k.AspNetCore.Correlator.Validation;

namespace W4k.AspNetCore.Correlator.DocsSnippets.Snippets;

internal static class ReadmeSnippets
{
    public static void Startup(string[] args)
    {
        #region readme-startup
        var builder = WebApplication.CreateBuilder(args);
        builder.Services.AddDefaultCorrelator();

        var app = builder.Build();

        // register as first middleware
        // (or as soon as possible to benefit from having correlation ID)
        app.UseCorrelator();

        // ...
        app.Run();
        #endregion
    }

    public static void Forwarding(WebApplicationBuilder builder)
    {
        #region readme-forwarding
        // named HTTP client
        builder.Services
            .AddHttpClient("DummyClient")
            .WithCorrelation();

        // typed HTTP client
        builder.Services
            .AddHttpClient<FooClient>()
            .WithCorrelation();

        // registering HTTP message handler manually
        builder.Services
            .AddHttpClient("FizzClient")
            .AddHttpMessageHandler<CorrelatorHttpMessageHandler>();

        // registering HTTP client with custom settings
        // (global options - CorrelatorOptions.Forward - won't be used)
        builder.Services
            .AddHttpClient<LegacyClient>()
            .WithCorrelation(PropagationSettings.PropagateAs("X-Legacy-Correlation-Id"));

        // ...
        #endregion
    }

    public static void Validation(WebApplicationBuilder builder)
    {
        #region readme-validation
        builder.Services
            .AddDefaultCorrelator()
            .WithValidator(new CorrelationValueLengthValidator(64));
        #endregion
    }

    public static void Security(WebApplicationBuilder builder)
    {
        #region readme-security
        builder.Services
            .AddDefaultCorrelator()
            .WithDefaultValidator();
        #endregion
    }

    private sealed class FooClient;

    private sealed class LegacyClient;
}
