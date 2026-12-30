using Hasana.Application.Attachments;
using Hasana.Application.Decisions;
using Hasana.Application.Goals;
using Hasana.Application.People;
using Hasana.Application.Portfolios;
using Hasana.Application.RichText;
using Hasana.Application.Sections;
using Hasana.Domain.People;
using Hasana.Domain.Projects;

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
    PersonSummary? Owner = null) : IDescribedItem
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

    /// <summary>How far each named section is, in the project's order; empty without one.</summary>
    public IReadOnlyList<SectionProgress> Sections { get; init; } = [];

    /// <summary>The Overview of <paramref name="project" />.</summary>
    public static ProjectOverview From(Project project, ProjectOverviewReadout readout) => new(
        readout.CanEdit,
        readout.Description,
        readout.DescriptionHtml,
        readout.Members,
        readout.Counts,
        readout.Activity,
        readout.HasMoreActivity,
        readout.Owner is null ? null : PersonSummary.From(readout.Owner))
    {
        DescriptionVersion = project.DescriptionVersion,
        Decisions = readout.Decisions,
        Milestones = readout.Milestones,
        Roles = readout.Roles,
        KeyResources = readout.KeyResources,
        Headline = readout.Headline,
        Portfolios = readout.Portfolios,
        Goals = readout.Goals,
        Sections = readout.Sections,
    };

    /// <summary>The Overview once <paramref name="edit" /> is made to the project.</summary>
    public ProjectOverview With(ProjectEditBase edit) => this with
    {
        Owner = edit is ProjectEditBase.ToOwner named ? named.Owner : Owner,
        Headline = Headline?.With(edit),
    };

    /// <summary>The Overview of a completed project that is open again.</summary>
    public ProjectOverview Reopened() => this with { Headline = Headline?.Reopened() };

    /// <summary>The Overview with <paramref name="role" /> given, in the place of the one its person held or else last.</summary>
    public ProjectOverview WithRole(ProjectRoleView role) => this with
    {
        Roles = Roles.Any(held => held.Person.Id == role.Person.Id) ? Roles.Select(held => held.Person.Id == role.Person.Id ? role : held).ToList() : [.. Roles, role],
    };

    /// <summary>The Overview with <paramref name="resources" /> as the Key resources.</summary>
    public ProjectOverview WithKeyResources(IReadOnlyList<AttachmentView> resources) => this with { KeyResources = resources };

    /// <summary>The Overview without the role of the person with <paramref name="personId" />.</summary>
    public ProjectOverview WithoutRole(long personId) => this with { Roles = Roles.Where(role => role.Person.Id != personId).ToList() };
}

/// <summary>What is read beside a project for its Overview, as far as the caller may see it.</summary>
public sealed record ProjectOverviewReadout(
    bool CanEdit,
    string Description,
    string DescriptionHtml,
    IReadOnlyList<ProjectMemberSummary>? Members,
    OverviewCounts Counts,
    IReadOnlyList<ProjectActivityView> Activity,
    bool HasMoreActivity,
    Person? Owner)
{
    public required IReadOnlyList<ProjectDecisionEntry> Decisions { get; init; }

    public required ProjectMilestones? Milestones { get; init; }

    public required IReadOnlyList<ProjectRoleView> Roles { get; init; }

    public required IReadOnlyList<AttachmentView> KeyResources { get; init; }

    public required ProjectHeadline? Headline { get; init; }

    public required IReadOnlyList<PortfolioSummary> Portfolios { get; init; }

    public required IReadOnlyList<GoalRow> Goals { get; init; }

    public required IReadOnlyList<SectionProgress> Sections { get; init; }
}
