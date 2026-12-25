using Hasana.Application.Attachments;
using Hasana.Application.Decisions;
using Hasana.Application.Goals;
using Hasana.Application.People;
using Hasana.Application.Portfolios;

namespace Hasana.Application.Projects;

/// <summary>What a project's Overview tab shows; <c>Description</c> is empty unless <c>CanEdit</c>, and <c>Members</c> is null for a Public project.</summary>
/// <param name="HasMoreActivity">Whether the Project activity holds more than <paramref name="Activity" /> shows.</param>
public sealed record ProjectOverview(
    bool CanEdit,
    string Description,
    string DescriptionHtml,
    IReadOnlyList<ProjectMemberSummary>? Members,
    OverviewCounts Counts,
    IReadOnlyList<ProjectActivityView> Activity,
    bool HasMoreActivity,
    PersonSummary? Owner = null)
{
    /// <summary>The most Decisions the Overview shows.</summary>
    public const int LATEST_DECISIONS = 5;

    /// <summary>Which writing of the Project description it is.</summary>
    public int DescriptionVersion { get; init; }

    /// <summary>The newest Decisions of the project on tasks the caller may read and its standing Recorded decisions, at most <see cref="LATEST_DECISIONS" />.</summary>
    public IReadOnlyList<ProjectDecisionEntry> Decisions { get; init; } = [];

    /// <summary>The Milestones of a Delivery project; null for a Backlog.</summary>
    public ProjectMilestones? Milestones { get; init; }

    /// <summary>The Project roles, the Project owner's first when they hold one, the rest by name.</summary>
    public IReadOnlyList<ProjectRoleView> Roles { get; init; } = [];

    /// <summary>The Key resources, the first added first, each removable when the caller may change them.</summary>
    public IReadOnlyList<AttachmentView> KeyResources { get; init; } = [];

    /// <summary>What the project reports at a glance, a Backlog its Backlog health, as the Overview header and its row in a portfolio show it.</summary>
    public ProjectHeadline? Headline { get; init; }

    /// <summary>The portfolios listing the project that the caller may read, by name.</summary>
    public IReadOnlyList<PortfolioSummary> Portfolios { get; init; } = [];

    /// <summary>The goals the project is connected to that the caller may read, the period that ends first leading, then by name.</summary>
    public IReadOnlyList<GoalRow> Goals { get; init; } = [];
}
