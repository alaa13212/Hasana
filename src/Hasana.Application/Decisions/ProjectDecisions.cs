using Hasana.Application.People;

namespace Hasana.Application.Decisions;

/// <summary>The Decisions of a project that pass a <see cref="ProjectDecisionsQuery" />, standing and superseded apart, newest first by date decided, its withdrawn Recorded decisions that pass it, the last withdrawn first, and whether the caller may change the project.</summary>
/// <param name="Deciders">Everyone who decided one of the project's Decisions the caller may read, by name, whatever the query narrows.</param>
/// <param name="WithdrawnCount">How many withdrawn Recorded decisions pass the query, however many <paramref name="Withdrawn" /> holds, as <paramref name="SupersededCount" /> counts the superseded.</param>
public sealed record ProjectDecisions(
    IReadOnlyList<ProjectDecisionEntry> Items,
    IReadOnlyList<RecordedDecisionSummary> Withdrawn,
    IReadOnlyList<PersonSummary> Deciders,
    bool HasMore,
    int WithdrawnCount,
    bool HasMoreWithdrawn,
    bool CanRecord,
    IReadOnlyList<ProjectDecisionEntry> Superseded,
    int SupersededCount,
    bool HasMoreSuperseded);
