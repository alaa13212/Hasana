using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Reviews;

/// <summary>Reads the Review types a task offers and the hand-off it would return along.</summary>
internal interface IReviewTypes
{
    /// <summary>The types <paramref name="task" /> offers, by their team's name and their own.</summary>
    Task<IReadOnlyList<TypeOffer>> ReadOfferedAsync(TaskItem task, CancellationToken cancellationToken);

    /// <summary>The type the task offers as <paramref name="choice" /> names it, refused when it offers none such.</summary>
    Task<TypeOffer> RequireOfferedAsync(TypeChoice choice, CancellationToken cancellationToken);

    /// <summary>The hand-off the open task returns along on approval; null when nobody handed it off.</summary>
    Task<ChainReturn?> ReadReturnAsync(TaskItem task, CancellationToken cancellationToken);
}

/// <summary>A type a task offers, the team of the person just before the assignee that it is offered through, and that person.</summary>
internal readonly record struct TypeOffer(ReviewType Type, long SourceTeamId, long PersonBeforeId);

/// <summary>A Review type of one kind chosen for a task.</summary>
internal readonly record struct TypeChoice(TaskItem Task, long TypeId, ReviewKind Kind);
