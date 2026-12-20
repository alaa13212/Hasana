using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>A project in the workspace, as a list of projects shows it, with whether the caller pinned it to their side navigation.</summary>
public sealed record ProjectSummary(long Id, string Name, ProjectKind Kind, ProjectVisibility Visibility, long TeamId, string TeamName, bool IsPinned = false)
{
    /// <summary>Whether the project is completed.</summary>
    public bool IsCompleted { get; init; }

    /// <summary>
    ///     Whether the project is archived, which keeps it out of the side navigation, the default project list, the team page's project list and project pickers,
    ///     the filter builder's and the mention picker's among them.
    /// </summary>
    public bool IsArchived { get; init; }

    /// <summary>Whether the project is an open Delivery project whose Target finish has passed.</summary>
    public bool IsLate { get; init; }

    /// <summary>The summary of <paramref name="project" />, whose team is loaded, not marked late.</summary>
    public static ProjectSummary From(Project project, bool isPinned) =>
        new(project.Id, project.Name, project.Kind, project.Visibility, project.TeamId, project.Team.Name, isPinned) { IsCompleted = project.IsCompleted, IsArchived = project.IsArchived };

    /// <summary>The summary of <paramref name="project" />, whose team is loaded, marked late as it stands on the day <paramref name="listing" /> holds.</summary>
    public static ProjectSummary From(Project project, ProjectListing listing) => From(project, listing.IsPinned) with { IsLate = project.IsLateOn(listing.Today) };
}

/// <summary>What a list of projects adds to one project: whether the caller pinned it, and the workspace's today.</summary>
public readonly record struct ProjectListing(bool IsPinned, DateOnly Today);
