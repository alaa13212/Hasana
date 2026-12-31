using Hasana.Domain.AccessRequests;
using Hasana.Domain.Goals;
using Hasana.Domain.Inbox;
using Hasana.Domain.Names;
using Hasana.Domain.People;
using Hasana.Domain.Reviews;

namespace Hasana.Infrastructure.Inbox;

/// <summary>What a notice names, to be worded: its kind, who produced it by kind and name, empty for a Rule the reader may not know, the task and, for a team mention, the team, for a new connection, its client, for an infected file, its name, for a finished crawl, the items Asana did not share or Hasana refused to download, for a mapping that awaits sign-off, the rows, for a row sent back or a notice about a project, portfolio, goal or Form, that item, as Project, for a Daily check that cannot run the name of its channel, as Project too, for an Access request the kind of item asked for with its name when the recipient may read it and its owning team, none for an Organisation goal, for a closed goal its result, for a Rule that needs fixing its name and whether it is one of the recipient's own on their My Tasks, for a mention on a task the text that holds it, whether the item is worded without its name, as a private one, and for Appreciations who gave them.</summary>
internal readonly record struct NoticeWording(NoticeKind Kind, ActorKind ActorKind, string Actor, string? Task, string? Team, MentionPlace? MentionedIn, string? Client = null, string? File = null, int? RefusedItems = null, int? MappingRows = null, string? Project = null, AccessItemKind? AccessKind = null, GoalStatus? GoalResult = null, string? Rule = null, bool IsPrivate = false, bool IsOfMyRule = false, NamesAndOthers? Givers = null)
{
    /// <summary>Whether it tells of a verdict given in place of an earlier one.</summary>
    public bool IsVerdictChange { get; init; }

    /// <summary>What the Expected deliverable marked Not needed goes by; null for a notice of any other kind.</summary>
    public ExpectedDeliverableName? Expected { get; init; }

    /// <summary>What the Expected deliverables that were missing when the task was completed, or are again after malware was found in their file, go by; empty for none and for a notice of any other kind.</summary>
    public IReadOnlyList<ExpectedDeliverableName> MissingExpected { get; init; } = [];

    /// <summary>The name of the person a task was given to; null for one sent to a team, and for a notice of any other kind.</summary>
    public string? GivenTo { get; init; }

    /// <summary>Whether whoever gave the task took it on themselves.</summary>
    public bool IsGivenToActor { get; init; }
}
