using Hasana.Application.LiveUpdates;

namespace Hasana.Infrastructure.LiveUpdates;

/// <summary>What one or more changes reach, gathered and then resolved against the database.</summary>
internal sealed class SaveReach
{
    public HashSet<LiveItem> Items { get; } = new();

    public List<long> TaskIds { get; } = new();

    public List<long> ClosedAtChangedTaskIds { get; } = new();

    /// <summary>The tasks whose name changed, which reach the projects that list a subtask of theirs and the calendars and My Tasks that show one.</summary>
    public HashSet<long> RenamedTaskIds { get; } = new();

    public List<long> DescendantRoots { get; } = new();

    /// <summary>The tasks whose readers or homes the save changed: the descendant roots and the tasks below them.</summary>
    public HashSet<long> ResightedTaskIds { get; } = new();

    public List<long> ReviewerDeliverableIds { get; } = new();

    public List<long> TeamIds { get; } = new();

    public HashSet<long> PersonIds { get; } = new();

    public HashSet<long> AssigneeIds { get; } = new();

    public HashSet<long> FormerAssigneeIds { get; } = new();

    public HashSet<long> RoutingTeamIds { get; } = new();

    public HashSet<long> TaskTeamIds { get; } = new();

    public HashSet<long> ReseatedTeamIds { get; } = new();

    public HashSet<long> DeactivationIds { get; } = new();

    /// <summary>The projects whose readers or rows changed or that posted a Status update or whose goals changed, which reach the portfolios listing them, the portfolios above those and the goals they are connected to.</summary>
    public HashSet<long> ListedProjectIds { get; } = new();

    /// <summary>The projects whose name or readers changed, which reach the calendars and My Tasks that show a task they list.</summary>
    public HashSet<long> ResightedProjectIds { get; } = new();

    /// <summary>The portfolios whose name, visibility or readers changed, which reach the Overviews of the projects they list and the goals they are connected to.</summary>
    public HashSet<long> ListingPortfolioIds { get; } = new();

    /// <summary>The portfolios whose items or goals changed or that an Access request asks for, which reach their pages, the pages of the portfolios above them and the goals they are connected to.</summary>
    public HashSet<long> ShownPortfolioIds { get; } = new();

    /// <summary>The projects whose Milestones changed, which reach the goals they are connected to and every goal above those.</summary>
    public HashSet<long> MilestoneProjectIds { get; } = new();

    /// <summary>The goals that changed or that an Access request asks for, which reach the pages of every goal above them and of those directly under them, and the projects and portfolios showing them.</summary>
    public HashSet<long> ConnectedGoalIds { get; } = new();

    /// <summary>Whether the save changed a Number or Duration field, which reaches every Workload.</summary>
    public bool IsEveryWorkloadReached { get; set; }

    /// <summary>The items reached on their own, whose Workloads, portfolios and people the save leaves as they were.</summary>
    public HashSet<LiveItem> LoneItems { get; } = new();

    /// <summary>The tasks whose Likes changed, which reach the projects listing them and nothing else around them.</summary>
    public HashSet<long> LikedTaskIds { get; } = new();

    /// <summary>The deliverable kinds whose name or icon changed, which reach the tasks with a deliverable of theirs.</summary>
    public HashSet<long> RestyledKindIds { get; } = new();

    /// <summary>The Tags whose name, colour or listings changed, which reach the projects listing a task that carries one and the Inboxes holding an item about such a task.</summary>
    public HashSet<long> ReshownTagIds { get; } = new();

    /// <summary>The comments on Status updates that were deleted or brought back, which reach the Inboxes holding an item about them.</summary>
    public HashSet<long> HiddenOrShownCommentIds { get; } = new();

    /// <summary>The projects with an Offered form that changed, or a Form that was offered or taken off, which reach the Intake of the team that owns them.</summary>
    public HashSet<long> OfferingProjectIds { get; } = new();

    /// <summary>The projects whose Forms began or ceased to take answers, which reach the Intake of the team that owns them when one of the Forms is offered.</summary>
    public HashSet<long> FinishedOrResumedProjectIds { get; } = new();

    /// <summary>Whether the save changed the capacity every Intake shows.</summary>
    public bool IsEveryIntakeReached { get; set; }

    /// <summary>Whether the save changed the completion window every Backlog counts by.</summary>
    public bool IsEveryBacklogReached { get; set; }

    /// <summary>Adds the item of <paramref name="kind" /> with <paramref name="id" />.</summary>
    public void Add(LiveItemKind kind, long id) => Items.Add(new LiveItem(kind, id));
}
