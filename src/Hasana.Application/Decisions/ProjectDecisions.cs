using Hasana.Application.People;

namespace Hasana.Application.Decisions;

/// <summary>The Decisions of a project that pass a <see cref="ProjectDecisionsQuery" />, newest first by date decided.</summary>
/// <param name="Deciders">Everyone who decided one of the project's Decisions the caller may read, by name, whatever the query narrows.</param>
/// <param name="HasMore">Whether more pass the query than <paramref name="Items" /> holds.</param>
public sealed record ProjectDecisions(IReadOnlyList<ProjectDecision> Items, IReadOnlyList<PersonSummary> Deciders, bool HasMore);
