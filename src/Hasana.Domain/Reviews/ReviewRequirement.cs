namespace Hasana.Domain.Reviews;

/// <summary>Whose Approve a project requires on its Work reviews: its Required reviewers, and everyone who may review the task.</summary>
public sealed record ReviewRequirement(IReadOnlyList<long> RequiredIds, IReadOnlySet<long> AbleIds)
{
    /// <summary>
    ///     The ids of those required on <paramref name="deliverable" />, null for a new one, whose Author has <paramref name="authorId" />: each Required reviewer, or
    ///     whoever stands in for them, who may review.
    /// </summary>
    public IReadOnlyList<long> SeatsOn(Deliverable? deliverable, long authorId)
    {
        IReadOnlyDictionary<long, long> standIns = StandInsOn(deliverable, authorId);
        return RequiredIds.Where(id => id != authorId).Select(id => standIns.GetValueOrDefault(id, id)).Where(AbleIds.Contains).Distinct().ToList();
    }

    /// <summary>The ids of the Required reviewers who may no longer review and have nobody standing in for them on <paramref name="deliverable" />, null for a new one.</summary>
    public IReadOnlyList<long> UnableOn(Deliverable? deliverable, long authorId)
    {
        IReadOnlyDictionary<long, long> standIns = StandInsOn(deliverable, authorId);
        return RequiredIds.Where(id => id != authorId && !AbleIds.Contains(id) && !standIns.ContainsKey(id)).ToList();
    }

    /// <summary>The id of who stands in for each Required reviewer of <paramref name="deliverable" /> somebody does, may review and is not its Author.</summary>
    private IReadOnlyDictionary<long, long> StandInsOn(Deliverable? deliverable, long authorId) =>
        (deliverable?.Reviewers ?? []).Where(reviewer => reviewer.StandsInForId is not null && reviewer.PersonId != authorId && AbleIds.Contains(reviewer.PersonId))
        .DistinctBy(reviewer => reviewer.StandsInForId)
        .ToDictionary(reviewer => reviewer.StandsInForId!.Value, reviewer => reviewer.PersonId);
}
