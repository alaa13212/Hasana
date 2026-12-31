namespace Hasana.Domain.Reviews;

/// <summary>What the asking side sets on an Expected deliverable.</summary>
/// <param name="KindId">The id of the kind expected; null for none.</param>
/// <param name="Approver">Who is to approve it; null for nobody.</param>
public sealed record ExpectedDeliverableValues(long? KindId, string Name, string Note, ExpectedApprover? Approver);
