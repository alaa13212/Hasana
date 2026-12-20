using Hasana.Application.People;

namespace Hasana.Application.Decisions;

/// <summary>The Decisions of a project that pass a <see cref="ProjectDecisionsQuery" />, newest first by date decided, and its withdrawn Recorded decisions that pass it, the last withdrawn first.</summary>
/// <param name="Deciders">Everyone who decided one of the project's Decisions the caller may read, by name, whatever the query narrows.</param>
/// <param name="HasMore">Whether more pass the query than <paramref name="Items" /> holds.</param> <param name="CanRecord">Whether the caller may change the project.</param>
public sealed record ProjectDecisions(
    IReadOnlyList<ProjectDecisionEntry> Items,
    IReadOnlyList<RecordedDecisionSummary> Withdrawn,
    IReadOnlyList<PersonSummary> Deciders,
    bool HasMore,
    bool CanRecord);
