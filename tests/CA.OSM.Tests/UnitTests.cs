using System.Security.Claims;
using CA.OSM.Contracts;
using CA.OSM.Features.Campaign;
using CA.OSM.Features.Internal;
using CA.OSM.Infrastructure;
using CA.OSM.Infrastructure.Helpers;
using Xunit;

namespace CA.OSM.Tests;

public class UnitTests
{
    private static readonly OsmOptions Options = new() { MaxDirectUsers = 3 };

    private static NotificationRequestedEvent Request() => new(
        "key-1", "CA.CRM", "ORDER", null, ["inapp", "INAPP", "push"], AudienceType.DirectUsers, ["u1", "u1"], "Hello");

    [Fact]
    public void Validate_normalizes_channels_and_users()
    {
        Assert.Null(BS_Internal.Validate(Request(), Options, out var n));
        Assert.Equal(["INAPP", "PUSH"], n!.Channels);
        Assert.Equal(["u1"], n.TargetUserIds!);
    }

    [Fact]
    public void Validate_rejects_bad_requests()
    {
        Assert.NotNull(BS_Internal.Validate(Request() with { Channels = ["FAX"] }, Options, out _));
        Assert.NotNull(BS_Internal.Validate(Request() with { TargetUserIds = ["a", "b", "c", "d"] }, Options, out _));
        Assert.NotNull(BS_Internal.Validate(Request() with { DataJson = "[1]" }, Options, out _));
        Assert.NotNull(BS_Internal.Validate(Request() with { Title = null }, Options, out _));
        Assert.NotNull(BS_Internal.Validate(Request() with { AudienceType = AudienceType.SegmentQuery }, Options, out _));
    }

    [Fact]
    public void Request_id_is_stable()
    {
        Assert.Equal(SqlHelpers.RequestIdOf("CA.CRM", "k"), SqlHelpers.RequestIdOf("ca.crm", "K"));
        Assert.NotEqual(SqlHelpers.RequestIdOf("CA.CRM", "k"), SqlHelpers.RequestIdOf("CA.PM", "k"));
    }

    [Fact]
    public void Renderer_picks_language_and_encodes_html()
    {
        TemplateRow[] templates =
        [
            new() { Lang = "vi", Subject = "Xin chào {{name}}", Body = "<p>{{name}}</p>" },
            new() { Lang = "en", Subject = "Hi {{name}}", Body = "<p>{{name}}</p>" }
        ];
        var r = new ContentRenderer(templates, null, null, """{"name":"<b>An</b>","ClickAction":"/orders/1"}""", true);
        Assert.Equal("Hi <b>An</b>", r.For("en").Title);
        Assert.Equal("Xin chào <b>An</b>", r.For("fr").Title);
        Assert.Equal("<p>&lt;b&gt;An&lt;/b&gt;</p>", r.For("en").Body);
        Assert.Equal("/orders/1", r.ClickAction);
    }

    [Fact]
    public void Admin_access_requires_role_or_scope()
    {
        var options = new OsmOptions { AdminRoles = ["Admin"] };
        ClaimsPrincipal User(params Claim[] c) => new(new ClaimsIdentity(c, "test"));
        Assert.False(OsmAccess.IsAdmin(User(new Claim("sub", "1")), options));
        Assert.True(OsmAccess.IsAdmin(User(new Claim(ClaimTypes.Role, "admin")), options));
        Assert.True(OsmAccess.IsAdmin(User(new Claim("scope", "x osm.admin")), options));
        Assert.True(OsmAccess.IsControlAllowed(User(new Claim("scope", "osm.campaign.control")), new OsmOptions()));
    }

    [Fact]
    public void Control_transitions_match_spec()
    {
        Assert.True(BS_Campaign.IsValidTransition("Running", "Pause"));
        Assert.True(BS_Campaign.IsValidTransition("Paused", "Resume"));
        Assert.True(BS_Campaign.IsValidTransition("Scheduled", "Stop"));
        Assert.False(BS_Campaign.IsValidTransition("Paused", "Pause"));
        Assert.False(BS_Campaign.IsValidTransition("Stopped", "Resume"));
        Assert.Equal("Paused", BS_Campaign.DesiredStateOf("Pause"));
    }
}
