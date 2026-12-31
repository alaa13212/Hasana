namespace Hasana.Application.Reviews;

/// <summary>Which Expected deliverable of which task.</summary>
public sealed record ExpectedDeliverableKey(long TaskId, long Id);
