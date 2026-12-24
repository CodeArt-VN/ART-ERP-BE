namespace ART.ERP.DAL.Examples;

/// <summary>
/// Practical CRUD + bulk sample for <see cref="Order"/>. Not registered in DI.
/// </summary>
public static class OrderDalSample
{
    public static async Task RunAsync(IDataAccess db, CancellationToken cancellationToken = default)
    {
        var created = new Order
        {
            CustomerCode = "C001",
            Total = 120.50m,
            CreatedAt = DateTime.UtcNow
        };

        await db.ExecuteAsync(
            "INSERT INTO dbo.Orders (CustomerCode, Total, CreatedAt) VALUES (@CustomerCode, @Total, @CreatedAt);",
            created,
            cancellationToken);

        var loaded = await db.QueryFirstOrDefaultAsync<Order>(
            "SELECT Id, CustomerCode, Total, CreatedAt FROM dbo.Orders WHERE CustomerCode = @CustomerCode;",
            new { created.CustomerCode },
            cancellationToken);

        if (loaded is not null)
        {
            loaded.Total = 150m;
            await db.ExecuteAsync(
                "UPDATE dbo.Orders SET Total = @Total WHERE Id = @Id;",
                loaded,
                cancellationToken);
        }

        var batch = new[]
        {
            new Order { Id = 1, CustomerCode = "C001", Total = 150m, CreatedAt = DateTime.UtcNow },
            new Order { Id = 2, CustomerCode = "C002", Total = 80m, CreatedAt = DateTime.UtcNow }
        };

        await db.BulkInsertAsync("dbo.Orders", batch, cancellationToken: cancellationToken);
        await db.BulkMergeAsync(
            "dbo.Orders",
            batch,
            keyColumns: ["Id"],
            updateColumns: ["CustomerCode", "Total", "CreatedAt"],
            cancellationToken: cancellationToken);

        await db.ExecuteAsync("DELETE FROM dbo.Orders WHERE Id = @Id;", new { Id = 2 }, cancellationToken);
        await db.BulkDeleteAsync("dbo.Orders", "Id", new[] { 1 }, cancellationToken: cancellationToken);
    }
}
