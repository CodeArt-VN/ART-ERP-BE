using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CA.DAL;

/// <summary>Writes the structured change log of a committed CRUD update.</summary>
internal static class CrudChangeLog
{
    private const int MaxTextLength = 500;
    private static readonly string[] Sensitive = ["password", "passwd", "secret", "token", "apikey", "api_key", "privatekey", "salt", "hash", "otp"];

    public static void Write(CrudContext ctx, string table, int id, IReadOnlyList<CrudFieldChange> diff)
    {
        if (diff.Count == 0 || !ctx.Db.Options.LogChanges) return;
        var logger = ctx.Http.RequestServices?.GetService<ILoggerFactory>()?.CreateLogger("CA.DAL.ChangeLog");
        if (logger is null || !logger.IsEnabled(LogLevel.Information)) return;

        logger.LogInformation(
            "CRUD update {Table} Id={Id} User={User} TenantId={TenantId} Changes={@Changes}",
            table, id, ctx.User, ctx.Db.TenantId, Sanitize(diff));
    }

    internal static CrudFieldChange[] Sanitize(IReadOnlyList<CrudFieldChange> diff)
        => diff.Select(change => Sensitive.Any(s => change.Field.Contains(s, StringComparison.OrdinalIgnoreCase))
                ? new CrudFieldChange(change.Field, "***", "***")
                : new CrudFieldChange(change.Field, Value(change.Old), Value(change.New)))
            .ToArray();

    private static object? Value(object? value) => value switch
    {
        string text when text.Length > MaxTextLength => text[..MaxTextLength] + "…",
        byte[] bytes => $"[{bytes.Length} bytes]",
        _ => value
    };
}
