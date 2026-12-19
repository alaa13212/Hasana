using Hasana.Application.People;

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
    PersonSummary? Owner = null);
