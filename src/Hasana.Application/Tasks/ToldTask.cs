using Hasana.Domain.Extensions;

namespace Hasana.Application.Tasks;

/// <summary>What the row of a list tells of its task before the task is read: the row itself and the project whose page shows it.</summary>
public sealed record ToldTask(TaskRow Row, long ProjectId)
{
    /// <summary>Whether the reader may change the task.</summary>
    public bool CanChange { get; init; }

    /// <summary>What the reader may do to it from its row; null while that is not known.</summary>
    public TaskRowRights? Rights { get; init; }

    /// <summary>Whether the row tells everything the reader may do to the task, which nobody reviews and no decision holds.</summary>
    public bool IsWhole => Rights?.Acts is not null && !Row.IsReviewed && !Row.Status.IsOnReviewPath();

    /// <summary>What <paramref name="row" /> tells; null when no project the reader may read shows it, or while it waits in an Intake.</summary>
    public static ToldTask? Of(TaskRow row, long? projectId) => projectId is { } id && !row.IsInIntake ? new ToldTask(row, id) : null;
}
