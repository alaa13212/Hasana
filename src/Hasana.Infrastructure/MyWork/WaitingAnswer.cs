using Hasana.Application.MyWork;

namespace Hasana.Infrastructure.MyWork;

/// <summary>A verdict, a decision or the answers to a Wizard round waited for on a task, or somebody else to ask for a stalled one, with everyone who owes it.</summary>
internal sealed class WaitingAnswer
{
    public required long TaskId { get; init; }

    public required OwedKind Kind { get; init; }

    /// <summary>The id of the deliverable, Decision request or Wizard round.</summary>
    public required long ItemId { get; init; }

    public required long AuthorId { get; init; }

    /// <summary>The team that waits to route it; null for none.</summary>
    public required long? TeamId { get; init; }

    /// <summary>The date it is wanted by; null for none.</summary>
    public required DateOnly? DueDate { get; init; }

    public required DateTimeOffset AskedAt { get; init; }

    /// <summary>The reviewers whose verdict is waited for.</summary>
    public IReadOnlyList<long> ReviewerIds { get; init; } = [];

    /// <summary>The person whose decision or answers are waited for, or the lead who has to ask somebody else; null for none.</summary>
    public long? AnswererId { get; init; }

    /// <summary>The lead a stalled one is left to, also one who may not ask somebody else; null while it is not stalled.</summary>
    public long? StallLeadId { get; init; }

    /// <summary>Whether the person with <paramref name="personId" /> owes it, with <paramref name="routers" /> being the people asked to act for each team.</summary>
    public bool IsOwedBy(long personId, IReadOnlyDictionary<long, long[]> routers) => OwersIn(routers).Contains(personId);

    /// <summary>The ids of the people who owe it, with <paramref name="routers" /> being the people asked to act for each team.</summary>
    public IEnumerable<long> OwersIn(IReadOnlyDictionary<long, long[]> routers)
    {
        IEnumerable<long> asked = AnswererId is { } answererId ? ReviewerIds.Append(answererId) : ReviewerIds;
        return asked.Concat(RoutersIn(routers));
    }

    /// <summary>The ids of the people who owe it only by being asked to act for its team, with <paramref name="routers" /> being those people for each team.</summary>
    public IEnumerable<long> OnlyRoutingIn(IReadOnlyDictionary<long, long[]> routers) => RoutersIn(routers).Except(ReviewerIds);

    private IEnumerable<long> RoutersIn(IReadOnlyDictionary<long, long[]> routers) => TeamId is { } teamId ? routers[teamId].Where(personId => personId != AuthorId) : [];
}
