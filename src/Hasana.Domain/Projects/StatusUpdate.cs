using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Names;
using Hasana.Domain.People;
using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Projects;

/// <summary>A Delivery project's report of how it is going.</summary>
[Index(nameof(ProjectId), nameof(PostedAt))]
public sealed class StatusUpdate : IWorkRecord
{
    public long Id { get; set; }

    public long ProjectId { get; set; }

    public StatusUpdateValue Value { get; set; }

    [StringLength(DisplayName.MAX_LENGTH)] public string Title { get; set; } = string.Empty;

    /// <summary>The current progress as stored: Rich text whose mentions name their items by id.</summary>
    [StringLength(TaskItem.MAX_DESCRIPTION_LENGTH)] public string CurrentProgress { get; set; } = string.Empty;

    /// <summary>What is next, stored as <see cref="CurrentProgress" /> is.</summary>
    [StringLength(TaskItem.MAX_DESCRIPTION_LENGTH)] public string NextSteps { get; set; } = string.Empty;

    /// <summary>Both written parts together, as they are read for mentions.</summary>
    public string WrittenText => $"{CurrentProgress}\n\n{NextSteps}";

    /// <summary>The id of the person who posted the update; null for a Former Asana user, whom an imported update names no more.</summary>
    public long? AuthorId { get; set; }

    /// <summary>Whether the author's agent posted the update for them.</summary>
    public bool IsByAgent { get; set; }

    public DateTimeOffset PostedAt { get; set; }

    public bool IsEdited { get; set; }

    /// <summary>Whether the update came from Asana.</summary>
    public bool IsImported { get; set; }

    /// <summary>The progress frozen when the update was posted; null for an imported update.</summary>
    public ProgressSnapshot? Progress { get; set; }

    public Project Project { get; set; } = null!;

    /// <summary>The person who posted the update; null as <see cref="AuthorId" /> is.</summary>
    public Person? Author { get; set; }
}
