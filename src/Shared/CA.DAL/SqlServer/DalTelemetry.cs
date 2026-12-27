using System.Diagnostics;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace CA.DAL;

/// <summary>
/// Single place that times SQL work, emits the <c>CA.DAL</c> activity, and logs slow or aborted commands.
/// </summary>
internal static class DalTelemetry
{
    public const string SourceName = "CA.DAL";

    private const int SqlTimeoutNumber = -2;
    private static readonly ActivitySource ActivitySource = new(SourceName);

    public static Activity? Start(string operation, string tenantId, DbRole role)
    {
        var activity = ActivitySource.StartActivity(operation, ActivityKind.Client);
        if (activity is not null)
        {
            activity.SetTag("db.system", "microsoft.sql_server");
            activity.SetTag("tenant.id", tenantId);
            activity.SetTag("db.role", RoleName(role));
        }

        return activity;
    }

    public static async Task<T> TrackAsync<T>(
        Activity? activity,
        ILogger logger,
        DalOptions options,
        string operation,
        string tenantId,
        DbRole role,
        CancellationToken cancellationToken,
        Func<Task<T>> action)
    {
        var start = Stopwatch.GetTimestamp();
        Exception? failure = null;
        try
        {
            return await action().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            failure = ex;
            throw;
        }
        finally
        {
            var elapsedMs = Math.Round(Stopwatch.GetElapsedTime(start).TotalMilliseconds, 2);
            activity?.SetTag("sql.elapsed_ms", elapsedMs);
            Report(activity, logger, options, operation, tenantId, role, elapsedMs, failure, cancellationToken);
        }
    }

    public static void ReportOpenFailure(
        Activity? activity,
        ILogger logger,
        string operation,
        string tenantId,
        DbRole role,
        double elapsedMs,
        Exception failure,
        CancellationToken cancellationToken)
    {
        activity?.SetTag("sql.elapsed_ms", 0d);
        activity?.SetStatus(ActivityStatusCode.Error, failure.GetType().Name);
        if (IsCancellation(failure, cancellationToken) || IsTimeout(failure))
        {
            logger.LogWarning(
                failure,
                "SQL connection open aborted {Operation} {SqlElapsedMs} TenantId={TenantId} DbRole={DbRole} TraceId={TraceId}",
                operation,
                Math.Round(elapsedMs, 2),
                tenantId,
                RoleName(role),
                Activity.Current?.TraceId.ToString());
        }
    }

    private static void Report(
        Activity? activity,
        ILogger logger,
        DalOptions options,
        string operation,
        string tenantId,
        DbRole role,
        double elapsedMs,
        Exception? failure,
        CancellationToken cancellationToken)
    {
        var roleName = RoleName(role);
        if (failure is not null)
        {
            activity?.SetStatus(ActivityStatusCode.Error, failure.GetType().Name);
            if (IsCancellation(failure, cancellationToken))
            {
                activity?.SetTag("sql.outcome", "cancelled");
                logger.LogWarning(
                    "SQL cancelled {Operation} {SqlElapsedMs} TenantId={TenantId} DbRole={DbRole} TraceId={TraceId}",
                    operation, elapsedMs, tenantId, roleName, Activity.Current?.TraceId.ToString());
                return;
            }

            if (IsTimeout(failure))
            {
                activity?.SetTag("sql.outcome", "timeout");
                logger.LogWarning(
                    failure,
                    "SQL timeout {Operation} {SqlElapsedMs} TenantId={TenantId} DbRole={DbRole} TraceId={TraceId}",
                    operation, elapsedMs, tenantId, roleName, Activity.Current?.TraceId.ToString());
                return;
            }
        }

        if (elapsedMs > options.SlowQueryMs)
        {
            activity?.SetTag("sql.slow", true);
            logger.LogWarning(
                "Slow SQL {Operation} {SqlElapsedMs} TenantId={TenantId} DbRole={DbRole} TraceId={TraceId}",
                operation, elapsedMs, tenantId, roleName, Activity.Current?.TraceId.ToString());
        }
        else if (logger.IsEnabled(LogLevel.Debug))
        {
            logger.LogDebug(
                "SQL {Operation} {SqlElapsedMs} TenantId={TenantId} DbRole={DbRole} TraceId={TraceId}",
                operation, elapsedMs, tenantId, roleName, Activity.Current?.TraceId.ToString());
        }
    }

    private static bool IsCancellation(Exception ex, CancellationToken cancellationToken)
        => ex is OperationCanceledException
           || (cancellationToken.IsCancellationRequested && ex is SqlException or InvalidOperationException);

    private static bool IsTimeout(Exception ex) => ex switch
    {
        TimeoutException => true,
        SqlException sql => sql.Number == SqlTimeoutNumber || sql.InnerException is TimeoutException,
        // SqlClient reports pool exhaustion as InvalidOperationException.
        InvalidOperationException invalid => invalid.Message.StartsWith("Timeout expired", StringComparison.OrdinalIgnoreCase),
        _ => false
    };

    private static string RoleName(DbRole role) => role == DbRole.ReadOnly ? "readonly" : "primary";
}
