using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Reviews;

/// <summary>Reads the teams a task offers Review types and deliverable kinds of, the types, and the hand-off it would return along.</summary>
internal interface IReviewTypes
{
    /// <summary>The teams whose types and kinds <paramref name="task" /> offers; null when nobody stands before its assignee.</summary>
    Task<TypeOffering?> ReadOfferingAsync(TaskItem task, CancellationToken cancellationToken);

    /// <summary>
    ///     The teams whose deliverable kinds <paramref name="task" /> offers: those of <see cref="ReadOfferingAsync" />, else those of the
    ///     teams its Requester, or failing that its assignee, or failing that <paramref name="callerId" />, is in.
    /// </summary>
    Task<TypeOffering?> ReadKindOfferingAsync(TaskItem task, long callerId, CancellationToken cancellationToken);

    /// <summary>The types <paramref name="task" /> offers, by their team's name and their own.</summary>
    Task<IReadOnlyList<TypeOffer>> ReadOfferedAsync(TaskItem task, CancellationToken cancellationToken);

    /// <summary>Whether <paramref name="task" /> offers a type of Work review besides those with <paramref name="waitingIds" />.</summary>
    Task<bool> HasWorkTypeLeftAsync(TaskItem task, IReadOnlyCollection<long> waitingIds, CancellationToken cancellationToken);

    /// <summary>The type the task offers as <paramref name="choice" /> names it, refused when it offers none such.</summary>
    Task<TypeOffer> RequireOfferedAsync(TypeChoice choice, CancellationToken cancellationToken);

    /// <summary>The hand-off the open task returns along on approval; null when nobody handed it off.</summary>
    Task<ChainReturn?> ReadReturnAsync(TaskItem task, CancellationToken cancellationToken);
}

/// <summary>The teams a task offers types and kinds of, each with the team of the person just before the assignee it is offered through, and that person.</summary>
internal readonly record struct TypeOffering(IReadOnlyDictionary<long, long> SourceOf, long PersonBeforeId);

/// <summary>A type a task offers, the team of the person just before the assignee that it is offered through, and that person.</summary>
internal readonly record struct TypeOffer(ReviewType Type, long SourceTeamId, long PersonBeforeId);

/// <summary>A Review type of one kind chosen for a task.</summary>
internal readonly record struct TypeChoice(TaskItem Task, long TypeId, ReviewKind Kind);
