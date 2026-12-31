namespace Hasana.Domain.Reviews;

/// <summary>Whose Approve a project requires on its Work reviews: its Required reviewers, and those among them and their stand-ins on the task who may review it.</summary>
public sealed record ReviewRequirement(IReadOnlyList<long> RequiredIds, IReadOnlySet<long> AbleIds)
{
    /// <summary>
    ///     The ids of those required on <paramref name="deliverable" />, null for a new one, which is the own work of those with <paramref name="ownerIds" />: each Required
    ///     reviewer, or whoever stands in for them, who may review and does not own it.
    /// </summary>
    public IReadOnlyList<long> SeatsOn(Deliverable? deliverable, IReadOnlyCollection<long> ownerIds)
    {
        IReadOnlyDictionary<long, long> standIns = StandInsOn(deliverable, ownerIds);
        return RequiredIds.Where(id => !ownerIds.Contains(id)).Select(id => standIns.GetValueOrDefault(id, id)).Where(AbleIds.Contains).Distinct().ToList();
    }

    /// <summary>The ids of the Required reviewers who may no longer review and have nobody standing in for them on <paramref name="deliverable" />, null for a new one.</summary>
    public IReadOnlyList<long> UnableOn(Deliverable? deliverable, long authorId)
    {
        long[] ownerIds = deliverable?.OwningAssigneeId is { } assigneeId ? [authorId, assigneeId] : [authorId];
        IReadOnlyDictionary<long, long> standIns = StandInsOn(deliverable, ownerIds);
        return RequiredIds.Where(id => !ownerIds.Contains(id) && !AbleIds.Contains(id) && !standIns.ContainsKey(id)).ToList();
    }

    /// <summary>
    ///     The ids of those required whom the round of <paramref name="deliverable" /> that waits goes without, or the next one that <paramref name="viewer" /> may ask for
    ///     would; none for an optional one, a pull request, or one that waits on a closed task.
    /// </summary>
    public IReadOnlyList<long> MissingOn(Deliverable deliverable, ReviewViewer viewer)
    {
        if (deliverable is not { IsOptional: false, IsMirrored: false, PullRequest: null })
            return [];

        if (!deliverable.IsPending)
            return viewer.CanChange ? UnableOn(deliverable, viewer.PersonId) : [];

        return viewer.IsTaskClosed ? [] : UnableOn(deliverable, deliverable.CurrentRound.AuthorId).Where(id => !deliverable.IsReviewer(id)).ToList();
    }

    /// <summary>The id of who stands in for each Required reviewer of <paramref name="deliverable" /> somebody does, may review and is none of <paramref name="ownerIds" />.</summary>
    private IReadOnlyDictionary<long, long> StandInsOn(Deliverable? deliverable, IReadOnlyCollection<long> ownerIds) =>
        (deliverable?.Reviewers ?? []).Where(reviewer => !ownerIds.Contains(reviewer.PersonId) && AbleIds.Contains(reviewer.PersonId))
        .SelectMany(reviewer => reviewer.StandsInForIds.Select(requiredId => (RequiredId: requiredId, reviewer.PersonId)))
        .DistinctBy(standIn => standIn.RequiredId)
        .ToDictionary(standIn => standIn.RequiredId, standIn => standIn.PersonId);
}
