using CA.DAL;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace CA.OSM.Execution.Middleware;

/// <summary>Maps unhandled exceptions to problem responses.</summary>
public sealed class OsmExecExceptionHandler : IExceptionHandler
{
    private readonly ILogger<OsmExecExceptionHandler> _logger;
    private readonly IProblemDetailsService _problems;

    /// <summary>Creates the handler.</summary>
    /// <param name="logger">Logger.</param>
    /// <param name="problems">Problem writer.</param>
    public OsmExecExceptionHandler(ILogger<OsmExecExceptionHandler> logger, IProblemDetailsService problems)
    {
        _logger = logger;
        _problems = problems;
    }

    /// <inheritdoc />
    public ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var (status, title, detail) = exception switch
        {
            CrudException crud => (crud.StatusCode, "Request rejected.", crud.Message),
            BadHttpRequestException bad => (bad.StatusCode, "Bad request.", bad.Message),
            _ => (StatusCodes.Status500InternalServerError, "An unexpected error occurred.", "The server failed to process this request.")
        };
        if (status >= 500) _logger.LogError(exception, "Unhandled exception for {Method} {Path}", httpContext.Request.Method, httpContext.Request.Path);

        httpContext.Response.StatusCode = status;
        return _problems.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = new ProblemDetails { Status = status, Title = title, Detail = detail, Instance = httpContext.Request.Path }
        });
    }
}
