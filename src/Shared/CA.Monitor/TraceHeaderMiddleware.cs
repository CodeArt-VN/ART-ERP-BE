using System.Diagnostics;
using Microsoft.AspNetCore.Http;

namespace CA.Monitor;

/// <summary>
/// Writes <c>X-Trace-Id</c> from the current W3C trace so clients can look the request up in Tempo.
/// </summary>
public sealed class TraceHeaderMiddleware
{
    public const string HeaderName = "X-Trace-Id";

    private readonly RequestDelegate _next;

    public TraceHeaderMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public Task InvokeAsync(HttpContext context)
    {
        context.Response.OnStarting(static state =>
        {
            var httpContext = (HttpContext)state;
            var traceId = Activity.Current?.TraceId.ToString();
            if (string.IsNullOrEmpty(traceId))
            {
                traceId = httpContext.TraceIdentifier;
            }

            httpContext.Response.Headers[HeaderName] = traceId;
            return Task.CompletedTask;
        }, context);

        return _next(context);
    }
}
