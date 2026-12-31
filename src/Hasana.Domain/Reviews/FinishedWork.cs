namespace Hasana.Domain.Reviews;

/// <summary>What a Deliverable of the task has to hand over for an Expected deliverable.</summary>
/// <param name="Link">Its link; empty for none.</param>
/// <param name="HasFiles">Whether files are on its current round.</param>
public readonly record struct FinishedWork(ReviewOutcome Outcome, string Link, bool HasFiles)
{
    /// <summary>What <paramref name="deliverable" />, whose rounds and attachments are loaded, has to hand over.</summary>
    public static FinishedWork Of(Deliverable deliverable) => new(deliverable.Outcome, deliverable.Link, deliverable.CurrentRound.Attachments.Count > 0);
}
