using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Names;
using Hasana.Domain.Teams;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Projects;

/// <summary>A project owned by one team, holding sections and tasks.</summary>
[Index(nameof(TeamId))]
public sealed class Project : INamed
{
    public long Id { get; set; }

    [StringLength(DisplayName.MAX_LENGTH)] public string Name { get; set; } = string.Empty;

    public ProjectKind Kind { get; set; }

    /// <summary>Who may read the project and its tasks.</summary>
    public ProjectVisibility Visibility { get; set; }

    /// <summary>The id of the team that owns the project.</summary>
    public long TeamId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public Team Team { get; set; } = null!;

    /// <summary>The people added to the project.</summary>
    public List<ProjectMember> Members { get; set; } = new();

    /// <summary>The filter the project's List view starts with.</summary>
    public TaskFilter DefaultFilter => Kind == ProjectKind.Backlog ? TaskFilter.OpenAndRecentlyClosed : TaskFilter.All;
}
