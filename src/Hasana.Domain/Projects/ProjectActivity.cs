using System.ComponentModel.DataAnnotations;
using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Projects;

/// <summary>One entry in a project's activity history: who changed what, from what, to what and when.</summary>
[Index(nameof(ProjectId), nameof(At))]
public sealed class ProjectActivity : IWorkRecord
{
    public const int MAX_VALUE_LENGTH = 100;

    public long Id { get; set; }

    public long ProjectId { get; set; }

    public long ActorId { get; set; }

    /// <summary>Whether the actor's agent made the change for them.</summary>
    public bool IsByAgent { get; set; }

    public DateTimeOffset At { get; set; }

    public ProjectActivityKind Kind { get; set; }

    /// <summary>The value before, when the kind records one.</summary>
    [StringLength(MAX_VALUE_LENGTH)] public string? From { get; set; }

    /// <summary>The value after, when the kind records one.</summary>
    [StringLength(MAX_VALUE_LENGTH)] public string? To { get; set; }

    public Project Project { get; set; } = null!;

    public Person Actor { get; set; } = null!;

    /// <summary>The descriptions before and after, when the entry is a description change.</summary>
    public ProjectDescriptionRevision? Revision { get; set; }
}
