namespace Hasana.Application.Reviews;

/// <summary>Which Expected deliverable to take off its task.</summary>
public sealed record RemoveExpectedDeliverableForm(long TaskId, long Id);
