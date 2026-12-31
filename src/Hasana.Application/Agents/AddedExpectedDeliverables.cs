namespace Hasana.Application.Agents;

/// <summary>What <c>change_expected_deliverables</c> answers: the ids of those it added, in the order sent.</summary>
public sealed record AddedExpectedDeliverables(IReadOnlyList<long> Ids);
