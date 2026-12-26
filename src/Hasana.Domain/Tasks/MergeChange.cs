using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Tasks;

/// <summary>What merging a duplicate its maker may still undo moved to the task that stays; the <see cref="StatusChange" /> of the same token holds the rejection of the duplicate.</summary>
[Index(nameof(Token), IsUnique = true)]
[Index(nameof(TaskId))]
public sealed class MergeChange : UndoableChangeBase
{
    /// <summary>The id of the task that stays.</summary>
    public long OriginalId { get; set; }

    /// <summary>The ids of the people whose Like of the duplicate the original got.</summary>
    public long[] AddedLikePersonIds { get; set; } = [];

    /// <summary>The ids of the tasks the duplicate was related to.</summary>
    public long[] RemovedRelatedIds { get; set; } = [];

    /// <summary>The ids of the tasks the original was related to in its place.</summary>
    public long[] AddedRelatedIds { get; set; } = [];

    /// <summary>The dependencies the duplicate had.</summary>
    public List<MovedDependency> RemovedDependencies { get; set; } = [];

    /// <summary>The dependencies the original got in their place.</summary>
    public List<MovedDependency> AddedDependencies { get; set; } = [];

    /// <summary>The places on My Tasks that the moved dependencies marked.</summary>
    public List<MovedTaskPlace> MovedPlaces { get; set; } = [];

    /// <summary>The ids of the two tasks and of every task that was linked to the duplicate.</summary>
    public long[] InvolvedTaskIds =>
    [
        .. new[] { TaskId, OriginalId }
            .Union(RemovedRelatedIds)
            .Union(RemovedDependencies.SelectMany(link => new[] { link.BlockingTaskId, link.BlockedTaskId })),
    ];
}
