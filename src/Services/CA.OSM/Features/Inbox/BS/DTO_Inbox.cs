namespace CA.OSM.Features.Inbox;

/// <summary>One in-app notification.</summary>
public sealed class InboxItem
{
    /// <summary>Inbox item id.</summary>
    public long Id { get; set; }

    /// <summary>Campaign id.</summary>
    public int CampaignId { get; set; }

    /// <summary>Title.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>Body.</summary>
    public string? Body { get; set; }

    /// <summary>Action to open.</summary>
    public string? ClickAction { get; set; }

    /// <summary>Whether the item was read.</summary>
    public bool IsRead { get; set; }

    /// <summary>Read time.</summary>
    public DateTime? ReadAt { get; set; }

    /// <summary>Creation time.</summary>
    public DateTime CreatedDate { get; set; }
}

/// <summary>A page of the inbox.</summary>
/// <param name="Items">Items, newest first.</param>
/// <param name="UnreadCount">Unread items of the user.</param>
/// <param name="NextBeforeId">Cursor for the next page, or null at the end.</param>
public sealed record InboxPage(IReadOnlyList<InboxItem> Items, int UnreadCount, long? NextBeforeId);

/// <summary>Marks one item or every item up to a watermark as read.</summary>
/// <param name="Id">Single item id.</param>
/// <param name="UpToId">Watermark: every unread item with an id up to this one.</param>
public sealed record MarkReadRequest(long? Id = null, long? UpToId = null);

/// <summary>Result of marking items read.</summary>
/// <param name="Updated">Items changed.</param>
public sealed record MarkReadResponse(int Updated);
