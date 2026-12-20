using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using W4k.AspNetCore.Correlator.Http;
using W4k.AspNetCore.Correlator.Options;

namespace W4k.AspNetCore.Correlator;

public class ResponseEmissionTests
{
    [Test]
    public async Task Emit_WhenAppPreSetsResponseHeader_ExpectAppHeaderPreserved()
    {
        // arrange
        using var host = new HostBuilder()
            .ConfigureWebHost(webBuilder =>
            {
                webBuilder.UseTestServer();
                webBuilder.ConfigureServices(services =>
                {
                    services.AddDefaultCorrelator(o =>
                    {
                        o.Emit = PropagationSettings.KeepIncomingHeaderName();
                    });
                });
                webBuilder.Configure(app =>
                {
                    app.UseCorrelator();
                    app.Run(async context =>
                    {
                        context.Response.Headers[HttpHeaders.CorrelationId] = "app-value";
                        await context.Response.WriteAsync("ok");
                    });
                });
            })
            .Build();

        await host.StartAsync();

        try
        {
            using var client = host.GetTestServer().CreateClient();
            using var request = new HttpRequestMessage(HttpMethod.Get, "/");
            request.Headers.Add(HttpHeaders.CorrelationId, "request-value");

            // act
            using var response = await client.SendAsync(request);

            // assert
            await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
            await Assert.That(response.Headers.GetValues(HttpHeaders.CorrelationId)).HasSingleItem();
            await Assert.That(response.Headers.GetValues(HttpHeaders.CorrelationId).Single()).IsEqualTo("app-value");
        }
        finally
        {
            await host.StopAsync();
        }
    }

    [Test]
    public async Task Emit_WhenCorrelationValueContainsCrlfWithoutValidator_ExpectServerError()
    {
        // Documents current late-failure behavior (see improvement review S4):
        // without a validator, a non-empty value containing CR/LF passes through to OnStarting,
        // where Kestrel rejects the invalid header value at response start.
        using var host = Host.CreateDefaultBuilder()
            .ConfigureWebHostDefaults(webBuilder =>
            {
                webBuilder.UseKestrel(options =>
                {
                    options.Listen(IPAddress.Loopback, 0);
                });
                webBuilder.ConfigureServices(services =>
                {
                    services.AddDefaultCorrelator(o =>
                    {
                        o.Emit = PropagationSettings.PropagateAs(HttpHeaders.CorrelationId);
                        o.Factory = _ => CorrelationId.FromString("123\r\nX-Injected: evil");
                    });
                });
                webBuilder.Configure(app =>
                {
                    app.UseCorrelator();
                    app.Run(async context =>
                    {
                        await context.Response.WriteAsync("ok");
                    });
                });
            })
            .Build();

        await host.StartAsync();

        try
        {
            var address = host.Services
                .GetRequiredService<IServer>()
                .Features
                .Get<IServerAddressesFeature>()!
                .Addresses
                .First();

            using var client = new HttpClient();
            using var response = await client.GetAsync(address);

            // assert
            await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.InternalServerError);
            await Assert.That(response.Headers.Contains(HttpHeaders.CorrelationId)).IsFalse();
            await Assert.That(response.Headers.Contains("X-Injected")).IsFalse();
        }
        finally
        {
            await host.StopAsync();
        }
    }
}
