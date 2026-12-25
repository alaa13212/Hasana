using Hasana.Domain.Comments;
using Hasana.Domain.Import;
using System.ComponentModel.DataAnnotations;
using System.Linq.Expressions;
using Hasana.Domain.Deletion;
using Hasana.Domain.Extensions;
using Hasana.Domain.Names;
using Hasana.Domain.People;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Microsoft.EntityFrameworkCore;
using Hasana.Domain.Views;
using Hasana.Domain.Visibility;

namespace Hasana.Domain.Projects;

/// <summary>A project owned by one team, holding sections and tasks.</summary>
[Index(nameof(TeamId))]
[Index(nameof(OwnerId))]
[Index(nameof(ImportLoadId), nameof(AsanaGid))]
public sealed class Project : DeletableBase, INamed, IWorkRecord, ISearchable, IImported, IDescribed
{
    private static readonly Func<ReaderFacts, bool> IS_READABLE = new ReaderConditions<ReaderFacts>(facts => facts.IsWorkspaceAdmin, facts => facts.IsPublic,
        facts => facts.CanWorkOnTeam, facts => facts.IsMember).MayRead.Compile();

    /// <summary>Whether a project is an open Delivery project whose Target finish is before the given day.</summary>
    private static readonly Expression<Func<Project, DateOnly, bool>> LATE =
        (project, today) => project.Kind == ProjectKind.Delivery && project.CompletedAt == null && project.TargetFinish < today;

    private static readonly Func<Project, DateOnly, bool> IS_LATE = LATE.Compile();

    /// <summary>Whether a project is completed.</summary>
    private static readonly Expression<Func<Project, bool>> COMPLETED = project => project.CompletedAt != null;

    private static readonly Func<Project, bool> IS_COMPLETED = COMPLETED.Compile();

    /// <summary>Whether a project is neither completed nor archived.</summary>
    public static readonly Expression<Func<Project, bool>> IS_IN_WORK = COMPLETED.Not().And(project => !project.IsArchived);

    /// <summary>Whether a project's open Forms take answers.</summary>
    public static readonly Expression<Func<Project, bool>> IS_TAKING_FORM_ANSWERS = IS_IN_WORK;

    private static readonly Func<Project, bool> TAKES_FORM_ANSWERS = IS_TAKING_FORM_ANSWERS.Compile();

    /// <summary>Whether nobody was told yet of the project's Target finish passing.</summary>
    private static readonly Expression<Func<Project, bool>> PAST_TARGET_FINISH_UNTOLD = project => project.PastTargetFinishToldFor != project.TargetFinish;

    private static readonly Func<Project, bool> IS_PAST_TARGET_FINISH_UNTOLD = PAST_TARGET_FINISH_UNTOLD.Compile();

    /// <summary>Which projects the side navigation, the team page and project pickers offer: those not archived.</summary>
    public static Expression<Func<Project, bool>> IsActive { get; } = project => !project.IsArchived;

    /// <summary>The projects completed.</summary>
    public static Expression<Func<Project, bool>> Completed { get; } = COMPLETED;

    public long Id { get; set; }

    [StringLength(DisplayName.MAX_LENGTH)] public string Name { get; set; } = string.Empty;

    public ProjectKind Kind { get; set; }

    /// <summary>Who may read the project and its tasks.</summary>
    public ItemVisibility Visibility { get; set; }

    /// <summary>The id of the team that owns the project.</summary>
    public long TeamId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>The id of the Project owner; null for none.</summary>
    public long? OwnerId { get; set; }

    /// <summary>Whether an approved Work review completes its task; else the task goes back to In progress.</summary>
    public bool ShouldCompleteOnApproval { get; set; } = ReviewRules.USUAL.ShouldCompleteOnApproval;

    /// <summary>Whether an Approve still counts once its deliverable is submitted again.</summary>
    public bool ShouldCountStaleApprovals { get; set; }

    /// <summary>Whether a pull request deliverable counts as approved only once it is merged.</summary>
    public bool ShouldRequireMerge { get; set; }

    /// <summary>When the project was completed; null while it is open.</summary>
    public DateTimeOffset? CompletedAt { get; private set; }

    /// <summary>The id of the person who completed the project; null while it is open and for one completed in Asana.</summary>
    public long? CompletedById { get; private set; }

    /// <summary>Whether the project was ever reopened in Hasana.</summary>
    public bool IsReopened { get; private set; }

    /// <summary>
    ///     Whether the project is archived: out of the side navigation, the default project list, the team page's project list and project pickers, the filter
    ///     builder's and the @ menu among them.
    /// </summary>
    public bool IsArchived { get; private set; }

    /// <summary>How often the project owes a Status update while it is a Delivery project.</summary>
    public StatusCadence StatusCadence { get; set; } = StatusCadence.EveryTwoWeeks;

    /// <summary>When the Status cadence last started: at creation, by a change, or on reopening or bringing back the project.</summary>
    public DateTimeOffset StatusCadenceSetAt { get; set; }

    /// <summary>The due day of the update the project was Status late for when its cadence last changed, owed until a later update; null for none.</summary>
    public DateOnly? StatusLateCarriedFor { get; set; }

    /// <summary>The due day of the last Status update reminder sent; null for none.</summary>
    public DateOnly? StatusRemindedFor { get; set; }

    /// <summary>The due day of the last Status late notice sent; null for none.</summary>
    public DateOnly? StatusLateToldFor { get; set; }

    /// <summary>How the project's tasks move when a task they wait on moves later.</summary>
    public ShiftMode ShiftMode { get; set; }

    /// <summary>The Delivery project's start date; null for none.</summary>
    public DateOnly? StartDate { get; private set; }

    /// <summary>The Delivery project's Target finish; null for none.</summary>
    public DateOnly? TargetFinish { get; private set; }

    /// <summary>The first Target finish ever set, kept when the Target finish moves or is cleared; null while none was set.</summary>
    public DateOnly? FirstTargetFinish { get; private set; }

    /// <summary>The Target finish whose passing the Project owner and the owning team's lead were last told of; null for none.</summary>
    public DateOnly? PastTargetFinishToldFor { get; set; }

    public long? ImportLoadId { get; set; }

    [StringLength(AsanaImport.MAX_GID_LENGTH)] public string? AsanaGid { get; set; }

    public ImportLoad? ImportLoad { get; set; }

    /// <summary>The Project description as stored: Rich text whose mentions name their items by id.</summary>
    [StringLength(TaskItem.MAX_DESCRIPTION_LENGTH)] public string Description { get; private set; } = string.Empty;

    /// <summary>How many times the description was written.</summary>
    public int DescriptionVersion { get; private set; }

    /// <summary>The last save of the description that an editor numbered.</summary>
    public SaveTurn DescriptionTurn { get; set; } = new();

    /// <summary>The folded text of the row that search looks in.</summary>
    public string SearchText { get; set; } = string.Empty;

    public Team Team { get; set; } = null!;

    /// <summary>The person who completed the project; null as <see cref="CompletedById" /> is.</summary>
    public Person? CompletedBy { get; set; }

    /// <summary>The person answerable for the project's Status updates.</summary>
    public Person? Owner { get; set; }

    /// <summary>The people added to the project.</summary>
    public List<ProjectMember> Members { get; set; } = new();

    /// <summary>The people every Work review of the project's tasks takes an Approve from.</summary>
    public List<ProjectRequiredReviewer> RequiredReviewers { get; set; } = new();

    /// <summary>Whether the project is completed.</summary>
    public bool IsCompleted => IS_COMPLETED(this);

    /// <summary>How the Work reviews of the project's tasks count.</summary>
    public ReviewRules ReviewRules => new(ShouldCompleteOnApproval, ShouldCountStaleApprovals, ShouldRequireMerge);

    /// <summary>Whether the project's open Forms take answers.</summary>
    public bool IsTakingFormAnswers => TAKES_FORM_ANSWERS(this);

    /// <summary>Has the Work reviews of the project's tasks count as <paramref name="rules" /> say.</summary>
    public void ReviewBy(ReviewRules rules) => (ShouldCompleteOnApproval, ShouldCountStaleApprovals, ShouldRequireMerge) = rules;

    /// <summary>Replaces the Project description.</summary>
    public void Describe(StoredText description)
    {
        Description = description.Value;
        DescriptionVersion++;
    }

    /// <summary>Marks the project completed by <paramref name="personId" />, null for a completion in Asana, at <paramref name="at" />.</summary>
    public void Complete(long? personId, DateTimeOffset at)
    {
        CompletedAt = at;
        CompletedById = personId;
    }

    /// <summary>Puts the project away in the archive.</summary>
    public void Archive() => IsArchived = true;

    /// <summary>Brings the project back from the archive at <paramref name="at" />, its Status cadence starting over then.</summary>
    public void Unarchive(DateTimeOffset at)
    {
        IsArchived = false;
        RestartStatusCadence(at);
    }

    /// <summary>Puts a completed project back to open at <paramref name="at" />, its Status cadence starting over then; a Target finish it has passed is told of again.</summary>
    public void Reopen(DateTimeOffset at)
    {
        CompletedAt = null;
        CompletedById = null;
        IsReopened = true;
        PastTargetFinishToldFor = null;
        RestartStatusCadence(at);
    }

    /// <summary>Sets the start date and Target finish, the first Target finish set staying the first.</summary>
    public void Plan(DateOnly? startDate, DateOnly? targetFinish)
    {
        StartDate = startDate;
        TargetFinish = targetFinish;
        FirstTargetFinish ??= targetFinish;
    }

    /// <summary>Marks a Target finish that passed before <paramref name="today" /> as already told of.</summary>
    public void CountPassedTargetFinishAsTold(DateOnly today)
    {
        if (TargetFinish < today)
            PastTargetFinishToldFor = TargetFinish;
    }

    /// <summary>Whether the project is an open Delivery project whose Target finish is before <paramref name="today" />.</summary>
    public bool IsLateOn(DateOnly today) => IS_LATE(this, today);

    /// <summary>Whether the project is late on <paramref name="today" /> and nobody was told yet of its Target finish passing.</summary>
    public bool HasPastTargetFinishNewsOn(DateOnly today) => IsLateOn(today) && IS_PAST_TARGET_FINISH_UNTOLD(this);

    /// <summary>The projects late on <paramref name="today" />: open Delivery projects whose Target finish is before it.</summary>
    public static Expression<Func<Project, bool>> LateOn(DateOnly today) => LATE.With(today);

    /// <summary>The projects late on <paramref name="today" /> whose Target finish nobody was told of passing yet.</summary>
    public static Expression<Func<Project, bool>> PastTargetFinishNewsOn(DateOnly today) => LATE.With(today).And(PAST_TARGET_FINISH_UNTOLD);

    /// <summary>The completion filter a project of <paramref name="kind" /> starts with in <paramref name="layout" />.</summary>
    public static TaskFilter DefaultFilterOf(ProjectKind kind, ViewLayout layout) => (kind, layout) switch
    {
        (ProjectKind.Backlog, ViewLayout.Calendar) => TaskFilter.Incomplete,
        (ProjectKind.Backlog, _) => TaskFilter.OpenAndRecentlyClosed,
        _ => TaskFilter.All,
    };

    /// <summary>The Shift mode a new project of <paramref name="kind" /> starts with: Consume buffer for a Delivery project, None for a Backlog.</summary>
    public static ShiftMode DefaultShiftModeOf(ProjectKind kind) => kind == ProjectKind.Delivery ? ShiftMode.ConsumeBuffer : ShiftMode.None;

    /// <summary>Whether a person with <paramref name="rights" /> in the owning team may be the Project owner.</summary>
    public static bool CanBeOwner(TeamRights rights) => rights.Has(TeamRight.WorkOnProjects);

    /// <summary>
    ///     Whether a person with <paramref name="rights" /> in the owning team may read the project, being a workspace admin or a Project
    ///     member or not as <paramref name="standing" /> says.
    /// </summary>
    public bool IsReadableBy(TeamRights rights, ReaderStanding standing) =>
        IS_READABLE(new ReaderFacts(standing.IsWorkspaceAdmin, Visibility == ItemVisibility.Public, rights.Has(TeamRight.WorkOnProjects), standing.IsMember));

    /// <summary>Folds the name into <see cref="SearchText" />.</summary>
    public void UpdateSearchText(IMarkdownText markdown) => SearchText = SearchFolding.Index(Name);

    /// <summary>Starts the Status cadence over at <paramref name="at" />, as for a new project: its period owes nothing and no late update is carried.</summary>
    private void RestartStatusCadence(DateTimeOffset at)
    {
        StatusCadenceSetAt = at;
        StatusLateCarriedFor = null;
    }

    private sealed record ReaderFacts(bool IsWorkspaceAdmin, bool IsPublic, bool CanWorkOnTeam, bool IsMember);
}
