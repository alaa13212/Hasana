using Hasana.Application.People;
using Hasana.Application.Teams;
using Hasana.Domain.Projects;
using Hasana.Domain.Visibility;

namespace Hasana.Application.Projects;

/// <summary>A project in the workspace, as a list of projects shows it, with whether the caller pinned it to their side navigation.</summary>
public sealed record ProjectSummary(long Id, string Name, ProjectKind Kind, ItemVisibility Visibility, long TeamId, string TeamName, bool IsPinned = false) : IDirectoryItem
{
    /// <summary>Whether the project is completed.</summary>
    public bool IsCompleted { get; init; }

    /// <summary>
    ///     Whether the project is archived, which keeps it out of the side navigation, the default project list, the team page's project list and project pickers,
    ///     the filter builder's and the @ menu among them.
    /// </summary>
    public bool IsArchived { get; init; }

    /// <summary>Whether the project is an open Delivery project whose Target finish has passed.</summary>
    public bool IsLate { get; init; }

    /// <summary>How the latest Status update says the project is going; null before the first and while <see cref="HasNoStatusSinceReopening" />.</summary>
    public StatusUpdateValue? Status { get; init; }

    /// <summary>Whether the project is open though its latest Status update is a Complete one, which leaves it without a status until the next.</summary>
    public bool HasNoStatusSinceReopening { get; init; }

    /// <summary>Whether a Status update is past its due day.</summary>
    public bool IsStatusLate { get; init; }

    /// <summary>The day the project starts; null for none.</summary>
    public DateOnly? StartDate { get; init; }

    /// <summary>The day the project is meant to finish; null for none.</summary>
    public DateOnly? TargetFinish { get; init; }

    /// <summary>The Project owner; null for none, or where the list does not name one.</summary>
    public PersonSummary? Owner { get; init; }

    /// <summary>The project's top-level tasks counted; null where the list does not count them.</summary>
    public ProjectTally? Tally { get; init; }

    /// <summary>Whether the caller has to do with the project: they pinned it, own it, share it, work in its team or have an open task in it.</summary>
    public bool IsYours { get; init; }

    /// <summary>Whether the caller works on the project, which lets them change its owner, dates and status; false where the list does not tell.</summary>
    public bool CanEdit { get; init; }

    /// <summary>The summary of <paramref name="project" />, whose team is loaded, marked late as it stands on the day <paramref name="listing" /> holds.</summary>
    public static ProjectSummary From(Project project, ProjectListing listing) =>
        new(project.Id, project.Name, project.Kind, project.Visibility, project.TeamId, project.Team.Name, listing.IsPinned)
        {
            IsCompleted = project.IsCompleted,
            IsArchived = project.IsArchived,
            IsLate = project.IsLateOn(listing.Today),
            Status = listing.Status.Status,
            HasNoStatusSinceReopening = listing.Status.HasNoneSinceReopening,
            IsStatusLate = listing.Status.IsLate,
            StartDate = project.StartDate,
            TargetFinish = project.TargetFinish
        };

    /// <summary>The summary of <paramref name="project" />, whose team and owner are loaded, with what the list of every project adds.</summary>
    public static ProjectSummary From(Project project, ProjectDirectoryEntry entry) =>
        From(project, new ProjectListing(entry.IsPinned, entry.Today, entry.Status)) with
        {
            Owner = project.Owner is { } owner ? PersonSummary.From(owner) : null,
            Tally = entry.Tally,
            IsYours = entry.IsYours || entry.IsPinned,
            CanEdit = entry.CanEdit,
        };

    /// <summary>The summary of the project pinned, or not when not <paramref name="isPinned" />.</summary>
    public ProjectSummary Pinned(bool isPinned) => this with { IsPinned = isPinned };

    /// <summary>The summary once <paramref name="edit" /> is made to the project.</summary>
    public ProjectSummary With(ProjectEditBase edit) => edit switch
    {
        ProjectEditBase.ToOwner named => this with { Owner = named.Owner },
        ProjectEditBase.ToStatus said => this with
        {
            Status = said.Status,
            HasNoStatusSinceReopening = false,
            IsStatusLate = false,
            IsCompleted = said.Status == StatusUpdateValue.Complete,
            IsLate = said.Status != StatusUpdateValue.Complete && IsLate,
        },
        ProjectEditBase.ToDates dates => this with
        {
            StartDate = dates.StartFrom(StartDate),
            TargetFinish = dates.TargetFinishFrom(TargetFinish),
            IsLate = !IsCompleted && dates.TargetFinishFrom(TargetFinish) < dates.Today,
        },
        _ => this,
    };
}

/// <summary>What a list of projects adds to one project: whether the caller pinned it, the workspace's today, and what its Status updates say.</summary>
public readonly record struct ProjectListing(bool IsPinned, DateOnly Today, ProjectStatusReadout Status);

/// <summary>What the list of every project adds to one: whether the caller pinned it, whether they have to do with it, its tasks counted, the workspace's today and what its Status updates say.</summary>
public readonly record struct ProjectDirectoryEntry(bool IsPinned, bool IsYours, ProjectTally Tally, DateOnly Today, ProjectStatusReadout Status)
{
    /// <summary>Whether the caller works on the project.</summary>
    public bool CanEdit { get; init; }
}
