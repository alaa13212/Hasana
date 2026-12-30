using Hasana.Application.MyWork;

namespace Hasana.Infrastructure.MyWork;

/// <summary>A verdict, a decision or the answers to a Wizard round waited for on a task, or somebody else to ask for a stalled one, with the date they are wanted by, if any, and when they were asked for.</summary>
internal sealed class OwedAnswer
{
    public required long TaskId { get; init; }

    public required OwedKind Kind { get; init; }

    public required DateOnly? DueDate { get; init; }

    public required DateTimeOffset AskedAt { get; init; }

    /// <summary>What <paramref name="answers" /> come to on each task by kind, whether the database reads them or they are in memory.</summary>
    public static IQueryable<OwedGroup> ByKind(IQueryable<OwedAnswer> answers) =>
        from answer in answers
        group answer.DueDate by new { answer.TaskId, answer.Kind }
        into ofKind
        select new OwedGroup { TaskId = ofKind.Key.TaskId, Kind = ofKind.Key.Kind, Count = ofKind.Count(), DueDate = ofKind.Min() };
}
