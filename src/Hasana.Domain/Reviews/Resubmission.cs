namespace Hasana.Domain.Reviews;

/// <summary>Submitting a new round of a deliverable with its updated terms.</summary>
public readonly record struct Resubmission(Deliverable Deliverable, DeliverableTerms Terms, RoundStart Start);
