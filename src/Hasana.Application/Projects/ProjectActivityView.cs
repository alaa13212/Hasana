using Hasana.Application.People;
using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>One entry of a project's activity history, with who made the change.</summary>
/// <param name="FromVisibility">The value before a Visibility change, as <paramref name="FromOwner" /> is before an owner change.</param>
/// <param name="RevisionId">The id to ask <see cref="IProjectOverviewService.GetDescriptionChangesAsync" /> by, for a description change.</param>
public sealed record ProjectActivityView(PersonSummary Actor, DateTimeOffset At, ProjectActivityKind Kind, ProjectVisibility? FromVisibility, ProjectVisibility? ToVisibility, long? RevisionId = null, PersonSummary? FromOwner = null, PersonSummary? ToOwner = null)
{
    /// <summary>The person whose role changed.</summary>
    public PersonSummary? RolePerson { get; init; }

    /// <summary>The role's label before, or the name of the Key resource taken off.</summary>
    public string? FromText { get; init; }

    /// <summary>The role's label after, or the name of the Key resource added or restored.</summary>
    public string? ToText { get; init; }
}
