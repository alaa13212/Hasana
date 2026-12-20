namespace Hasana.Application.Decisions;

/// <summary>Names earlier decisions by id as one reader sees them.</summary>
/// <param name="OfDecision">The view of the Recorded decision with an id.</param>
/// <param name="OfRequest">The view of the Decision of the request with an id.</param>
public readonly record struct SupersededNames(Func<long, SupersededDecisionView> OfDecision, Func<long, SupersededDecisionView> OfRequest);
