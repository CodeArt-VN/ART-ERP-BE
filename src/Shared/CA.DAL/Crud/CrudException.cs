namespace CA.DAL;

/// <summary>Client-facing CRUD or query error, returned as ProblemDetails.</summary>
public sealed class CrudException : Exception
{
    /// <summary>Creates the exception.</summary>
    /// <param name="message">Error detail.</param>
    /// <param name="statusCode">HTTP status code.</param>
    public CrudException(string message, int statusCode = 400) : base(message)
    {
        StatusCode = statusCode;
    }

    /// <summary>HTTP status code.</summary>
    public int StatusCode { get; }
}
