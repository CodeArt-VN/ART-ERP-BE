using CA.OSM.Contracts;
using CA.OSM.Features.Campaign;
using CA.OSM.Features.Inbox;
using CA.OSM.Features.Internal;
using CA.OSM.Features.Subscription;
using Microsoft.Extensions.Options;
using Xunit;

namespace CA.OSM.Tests;

public class PipelineTests(OsmDatabase fixture) : IClassFixture<OsmDatabase>
{
    private static NotificationRequestedEvent Direct(string key, string[] users, params string[] channels)
        => new(key, "CA.CRM", "ORDER", null, channels, AudienceType.DirectUsers, users, "Title", "Body", """{"ClickAction":"/x"}""");

    [SqlFact]
    public async Task Enqueue_is_idempotent_under_concurrency()
    {
        var request = Direct("idem-1", ["idem-user"], "INAPP");
        var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(async _ =>
        {
            await using var scope = fixture.Open();
            var (accepted, error) = await BS_Internal.Enqueue(scope.Db, Options.Create(new CA.OSM.Infrastructure.OsmOptions()), request, "test", OsmDatabase.Tenant, default);
            Assert.Null(error);
            return accepted!;
        }));
        Assert.Single(results.Select(r => r.RequestId).Distinct());
        Assert.Single(results, r => !r.Duplicate);

        await using var scope = fixture.Open();
        Assert.Equal(1, await scope.Db.ExecuteScalarAsync<int>(
            "SELECT COUNT(1) FROM dbo.tbl_OSM_Campaign WHERE RequestId = @RequestId", new { results[0].RequestId }));
        var again = await BS_Internal.Enqueue(scope.Db, Options.Create(new CA.OSM.Infrastructure.OsmOptions()), request, "test", OsmDatabase.Tenant, default);
        Assert.True(again.Accepted!.Duplicate);
    }

    [SqlFact]
    public async Task Inbox_and_subscription_use_config_tables()
    {
        await using var scope = fixture.Open();
        var db = scope.Db;
        var (affected, error) = await BS_Subscription.SyncUsers(db, new SyncUsersRequest(
        [
            new UserSnapshot("p1", "p1@example.com", "+84001"),
            new UserSnapshot("p2", "p2@example.com"),
            new UserSnapshot("p3")
        ]), default);
        Assert.Null(error);
        Assert.Equal(3, affected);

        Assert.Null((await BS_Subscription.UpsertDevice(db, "p1", new UpsertDeviceRequest("android", "live-1"), default)).Error);
        Assert.Null((await BS_Subscription.UpsertDevice(db, "p2", new UpsertDeviceRequest("IOS", "dead-2"), default)).Error);
        Assert.Null(await BS_Subscription.SetPreferences(db, "p2",
            new SetPreferencesRequest([new PreferenceItem(fixture.CategoryId, "email", false)], "en"), default));
        var prefs = await BS_Subscription.GetPreferences(db, "p2", default);
        Assert.Equal("en", prefs.PreferredLang);
        Assert.False(Assert.Single(prefs.Items).IsEnabled);

        await db.ExecuteAsync(
            "INSERT INTO dbo.tbl_OSM_InAppInbox (UserKey, CampaignId, Title, Body, ClickAction) VALUES (N'p1', 1, N'Title', N'Body', N'/x')");
        var page = await BS_Inbox.GetMy(db, "p1", null, 10, false, 15, default);
        Assert.Equal(1, page.UnreadCount);
        var item = Assert.Single(page.Items);
        Assert.Equal("/x", item.ClickAction);
        Assert.Equal(1, (await BS_Inbox.MarkRead(db, "p1", new MarkReadRequest(item.Id), default)).Updated);
        Assert.Equal(0, (await BS_Inbox.GetMy(db, "p1", null, 10, false, 15, default)).UnreadCount);
    }

    [SqlFact]
    public async Task Scheduled_enqueue_stays_scheduled()
    {
        await using var scope = fixture.Open();
        var request = Direct("sched-1", ["s1"], "INAPP") with { ScheduleTime = DateTime.UtcNow.AddHours(2) };
        var (accepted, error) = await BS_Internal.Enqueue(scope.Db, Options.Create(new CA.OSM.Infrastructure.OsmOptions()), request, "test", OsmDatabase.Tenant, default);
        Assert.Null(error);
        Assert.Equal("Scheduled", accepted!.DesiredState);
        Assert.Equal(0, await scope.Db.ExecuteScalarAsync<int>("SELECT COUNT(1) FROM dbo.tbl_OSM_OutboxEvent WHERE CampaignId = @Id", new { Id = accepted.CampaignId }));
    }

    [SqlFact]
    public async Task Control_pause_bumps_epoch_and_writes_outbox()
    {
        await using var scope = fixture.Open();
        var request = Direct("ctrl-1", ["c1"], "INAPP");
        var (accepted, error) = await BS_Internal.Enqueue(scope.Db, Options.Create(new CA.OSM.Infrastructure.OsmOptions()), request, "test", OsmDatabase.Tenant, default);
        Assert.Null(error);
        var (result, status, controlError) = await BS_Campaign.Control(
            scope.Db, accepted!.CampaignId, new ControlRequest("Pause"), "test", OsmDatabase.Tenant, null, default);
        Assert.Null(controlError);
        Assert.Equal(200, status);
        Assert.Equal("Paused", result!.DesiredState);
        Assert.Equal(2, result.Epoch);
        Assert.Equal(1, await scope.Db.ExecuteScalarAsync<int>(
            "SELECT COUNT(1) FROM dbo.tbl_OSM_OutboxEvent WHERE CampaignId = @Id AND EventType = 'CampaignControl'",
            new { Id = accepted.CampaignId }));
    }
}
