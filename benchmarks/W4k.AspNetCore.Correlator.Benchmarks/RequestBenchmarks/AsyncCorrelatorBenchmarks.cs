using System;
using System.Net.Http;
using System.Threading.Tasks;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Jobs;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using W4k.AspNetCore.Correlator.Options;

namespace W4k.AspNetCore.Correlator.Benchmarks.RequestBenchmarks;

/// <summary>
/// Benchmarks <see cref="CorrelatorMiddleware"/> when downstream middleware suspends asynchronously.
/// <see cref="AsyncDummyMiddleware"/> uses <see cref="Task.Yield"/> to guarantee suspension for
/// deterministic <see cref="MemoryDiagnoserAttribute"/> allocation comparisons; ThreadPool
/// scheduling introduces variance in absolute latency numbers.
/// </summary>
[MemoryDiagnoser]
[SimpleJob(RuntimeMoniker.Net10_0, baseline: true)]
[SimpleJob(RuntimeMoniker.Net11_0)]
[GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByJob)]
public class AsyncCorrelatorBenchmarks : IDisposable
{
    private readonly IHost _defaultHost;
    private readonly HttpClient _defaultClient;
    private readonly IHost _configuredHost;
    private readonly HttpClient _configuredClient;

    public AsyncCorrelatorBenchmarks()
    {
        _defaultHost = new HostBuilder().ConfigureWebHost(webHostBuilder =>
            {
                webHostBuilder
                    .UseTestServer()
                    .UseStartup<DefaultAsyncCorrelatorStartup>();
            })
            .Build();

        _defaultHost.Start();
        _defaultClient = _defaultHost.GetTestClient();

        _configuredHost = new HostBuilder().ConfigureWebHost(webHostBuilder =>
            {
                webHostBuilder
                    .UseTestServer()
                    .UseStartup<ConfiguredAsyncCorrelatorStartup>();
            })
            .Build();

        _configuredHost.Start();
        _configuredClient = _configuredHost.GetTestClient();
    }

    [Benchmark(Baseline = true)]
    public async Task DefaultCorrelatorAsyncRequest()
    {
        using var requestMessage = RequestFactory.CreateCorrelatedRequest();
        using var response = await _defaultClient.SendAsync(requestMessage);
    }

    [Benchmark]
    public async Task ConfiguredCorrelatorAsyncRequest()
    {
        using var requestMessage = RequestFactory.CreateCorrelatedRequest();
        using var response = await _configuredClient.SendAsync(requestMessage);
    }

    public void Dispose()
    {
        _defaultClient?.Dispose();
        _defaultHost?.Dispose();
        _configuredClient?.Dispose();
        _configuredHost?.Dispose();
    }
}

file class DefaultAsyncCorrelatorStartup
{
    public void ConfigureServices(IServiceCollection services)
    {
        services.AddDefaultCorrelator();
    }

    public void Configure(IApplicationBuilder app)
    {
        app.UseCorrelator();
        app.UseMiddleware<CorrelatedMiddleware>();
        app.UseMiddleware<AsyncDummyMiddleware>();
    }
}

file class ConfiguredAsyncCorrelatorStartup
{
    public void ConfigureServices(IServiceCollection services)
    {
        services.AddDefaultCorrelator(options =>
        {
            options.Emit = PropagationSettings.KeepIncomingHeaderName();
            options.ReplaceTraceIdentifier = true;
            options.LoggingScope = LoggingScopeSettings.IncludeLoggingScope();

            options.ReadFrom.Add("X-Correlation");
            options.ReadFrom.Add("X-Request");
            options.ReadFrom.Add("X-Trace-Id");
        });
    }

    public void Configure(IApplicationBuilder app)
    {
        app.UseCorrelator();
        app.UseMiddleware<CorrelatedMiddleware>();
        app.UseMiddleware<AsyncDummyMiddleware>();
    }
}
