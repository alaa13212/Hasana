using Hasana.Application.AccessRequests;
using Hasana.Application.Tasks;

namespace Hasana.Application.Inbox;

/// <summary>
///     What is read beside an Inbox item to list it: its <c>Text</c> in the page's language, else the recipient's saved one, the <c>PageProjectId</c> of the project whose page shows its task
///     to the recipient, if any, where the <c>AccessRequest</c> it is about stands, if any, what it asks (<c>Asked</c>: the Decision request's question or what tells the Deliverable from others), its <c>Standing</c>, and the name of what the text says it is about (<c>Subject</c>), if any.
/// </summary>
public readonly record struct InboxItemReadout(string Text, long? PageProjectId, AccessRequestView? AccessRequest = null, string? Asked = null, InboxItemStanding Standing = default, string? Subject = null)
{
    /// <summary>The name of the project <c>PageProjectId</c> names; null for none.</summary>
    public string? PageProjectName { get; init; }

    /// <summary>The start of the comment, answer or reason it tells of, or the note the Review round it is about was asked with; null for none.</summary>
    public string? Note { get; init; }

    /// <summary>The Tags the recipient sees on the task it is about, by name; none for an item about no task.</summary>
    public required IReadOnlyList<TagSummary> Tags { get; init; }

    /// <summary>The Inbox group the item shows in; null when it has a row of its own.</summary>
    public InboxGroupView? Group { get; init; }

    /// <summary>Whether the recipient may know by name the Rule whose change the item tells of.</summary>
    public bool IsRuleKnown { get; init; }

    /// <summary>Whether it is about an open Access request the recipient may answer.</summary>
    public bool IsAccessAnswerable { get; init; }
}
