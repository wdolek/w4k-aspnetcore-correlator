using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;

namespace W4k.AspNetCore.Correlator.Benchmarks;

internal class AsyncDummyMiddleware
{
    private readonly RequestDelegate _next;

    public AsyncDummyMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task Invoke(HttpContext httpContext)
    {
        await Task.Yield();
        await _next(httpContext);
    }
}
