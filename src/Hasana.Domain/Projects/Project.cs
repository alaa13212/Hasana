using Hasana.Domain.Comments;
using Hasana.Domain.Import;
using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Deletion;
using Hasana.Domain.Names;
using Hasana.Domain.People;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Projects;

/// <summary>A project owned by one team, holding sections and tasks.</summary>
[Index(nameof(TeamId))]
[Index(nameof(OwnerId))]
[Index(nameof(ImportLoadId), nameof(AsanaGid))]
public sealed class Project : DeletableBase, INamed, IWorkRecord, ISearchable, IImported
{
    private static readonly Func<ReaderFacts, bool> IS_READABLE = new ReaderConditions<ReaderFacts>(facts => facts.IsWorkspaceAdmin, facts => facts.IsPublic,
        facts => facts.CanWorkOnTeam, facts => facts.IsMember).MayRead.Compile();

    public long Id { get; set; }

    [StringLength(DisplayName.MAX_LENGTH)] public string Name { get; set; } = string.Empty;

    public ProjectKind Kind { get; set; }

    /// <summary>Who may read the project and its tasks.</summary>
    public ProjectVisibility Visibility { get; set; }

    /// <summary>The id of the team that owns the project.</summary>
    public long TeamId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>The id of the Project owner; null for none.</summary>
    public long? OwnerId { get; set; }

    /// <summary>Whether an approved Work review completes its task; else the task goes back to In progress.</summary>
    public bool ShouldCompleteOnApproval { get; set; } = true;

    /// <summary>Whether an Approve still counts once its deliverable is submitted again.</summary>
    public bool ShouldCountStaleApprovals { get; set; }

    /// <summary>Whether a pull request deliverable counts as approved only once it is merged.</summary>
    public bool ShouldRequireMerge { get; set; }

    /// <summary>How often the project owes a Status update while it is a Delivery project.</summary>
    public StatusCadence StatusCadence { get; set; } = StatusCadence.EveryTwoWeeks;

    /// <summary>When the Status cadence was last set, at creation or by a change.</summary>
    public DateTimeOffset StatusCadenceSetAt { get; set; }

    /// <summary>The due day of the update the project was Status late for when its cadence last changed, owed until a later update; null for none.</summary>
    public DateOnly? StatusLateCarriedFor { get; set; }

    /// <summary>The due day of the last Status update reminder sent; null for none.</summary>
    public DateOnly? StatusRemindedFor { get; set; }

    /// <summary>The due day of the last Status late notice sent; null for none.</summary>
    public DateOnly? StatusLateToldFor { get; set; }

    /// <summary>The Project description as stored: Rich text whose mentions name their items by id.</summary>
    [StringLength(TaskItem.MAX_DESCRIPTION_LENGTH)] public string Description { get; private set; } = string.Empty;

    /// <summary>The folded text of the row that search looks in.</summary>
    public string SearchText { get; set; } = string.Empty;

    /// <inheritdoc />
    public long? ImportLoadId { get; set; }

    /// <inheritdoc />
    [StringLength(AsanaImport.MAX_GID_LENGTH)] public string? AsanaGid { get; set; }

    /// <inheritdoc />
    public ImportLoad? ImportLoad { get; set; }

    public Team Team { get; set; } = null!;

    /// <summary>The person answerable for the project's Status updates.</summary>
    public Person? Owner { get; set; }

    /// <summary>The people added to the project.</summary>
    public List<ProjectMember> Members { get; set; } = new();

    /// <summary>The people every Work review of the project's tasks takes an Approve from.</summary>
    public List<ProjectRequiredReviewer> RequiredReviewers { get; set; } = new();

    /// <summary>The filter the project's List view starts with.</summary>
    public TaskFilter DefaultFilter => Kind == ProjectKind.Backlog ? TaskFilter.OpenAndRecentlyClosed : TaskFilter.All;

    /// <summary>Replaces the Project description.</summary>
    public void Describe(StoredText description) => Description = description.Value;

    /// <summary>Whether a person with <paramref name="rights" /> in the owning team may be the Project owner.</summary>
    public static bool CanBeOwner(TeamRights rights) => rights.Has(TeamRight.WorkOnProjects);

    /// <summary>
    ///     Whether a person with <paramref name="rights" /> in the owning team may read the project, being a workspace admin or a Project
    ///     member or not as <paramref name="standing" /> says.
    /// </summary>
    public bool IsReadableBy(TeamRights rights, ReaderStanding standing) =>
        IS_READABLE(new ReaderFacts(standing.IsWorkspaceAdmin, Visibility == ProjectVisibility.Public, rights.Has(TeamRight.WorkOnProjects), standing.IsMember));

    /// <summary>Folds the name into <see cref="SearchText" />.</summary>
    public void UpdateSearchText(IMarkdownText markdown) => SearchText = SearchFolding.Index(Name);

    private sealed record ReaderFacts(bool IsWorkspaceAdmin, bool IsPublic, bool CanWorkOnTeam, bool IsMember);
}
