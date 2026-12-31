namespace Hasana.Domain.Reviews;

/// <summary>What an approved Deliverable of the task has to hand over for an Expected deliverable.</summary>
/// <param name="Link">Its link; empty for none.</param>
/// <param name="HasFiles">Whether files are on its approved round.</param>
public readonly record struct FinishedWork(string Link, bool HasFiles)
{
    /// <summary>What <paramref name="deliverable" />, whose reviewers and rounds with their verdicts and attachments are loaded, has to hand over; null while it is not approved.</summary>
    public static FinishedWork? Of(Deliverable deliverable) => deliverable.ApprovedRound is { } round ? new FinishedWork(deliverable.Link, round.Attachments.Count > 0) : null;
}
