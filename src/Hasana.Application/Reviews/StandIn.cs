using Hasana.Application.People;

namespace Hasana.Application.Reviews;

/// <summary>Someone who took a review of the deliverable with <paramref name="DeliverableId" /> over from the Required reviewer with <paramref name="RequiredId" />, and is asked in their place.</summary>
public sealed record StandIn(long DeliverableId, long RequiredId, PersonSummary Person);
