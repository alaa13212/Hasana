using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Names;
using Hasana.Domain.People;
using Hasana.Domain.Teams;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Projects;

/// <summary>A project owned by one team, holding sections and tasks.</summary>
[Index(nameof(TeamId))]
public sealed class Project : INamed, IWorkRecord
{
    public long Id { get; set; }

    [StringLength(DisplayName.MAX_LENGTH)] public string Name { get; set; } = string.Empty;

    public ProjectKind Kind { get; set; }

    /// <summary>Who may read the project and its tasks.</summary>
    public ProjectVisibility Visibility { get; set; }

    /// <summary>The id of the team that owns the project.</summary>
    public long TeamId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>Whether an approved Work review completes its task; else the task goes back to In progress.</summary>
    public bool ShouldCompleteOnApproval { get; set; } = true;

    /// <summary>Whether an Approve still counts once its deliverable is submitted again.</summary>
    public bool ShouldCountStaleApprovals { get; set; }

    /// <summary>When the project was deleted; null while it stands.</summary>
    public DateTimeOffset? DeletedAt { get; set; }

    /// <summary>The id of the person who deleted the project; null while it stands.</summary>
    public long? DeletedById { get; set; }

    public Team Team { get; set; } = null!;

    public Person? DeletedBy { get; set; }

    /// <summary>The people added to the project.</summary>
    public List<ProjectMember> Members { get; set; } = new();

    /// <summary>The people every Work review of the project's tasks takes an Approve from.</summary>
    public List<ProjectRequiredReviewer> RequiredReviewers { get; set; } = new();

    /// <summary>Whether the project is deleted.</summary>
    public bool IsDeleted => DeletedAt is not null;

    /// <summary>The filter the project's List view starts with.</summary>
    public TaskFilter DefaultFilter => Kind == ProjectKind.Backlog ? TaskFilter.OpenAndRecentlyClosed : TaskFilter.All;
}
