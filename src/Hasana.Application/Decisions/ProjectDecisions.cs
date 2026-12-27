using Hasana.Application.People;

namespace Hasana.Application.Decisions;

/// <summary>The Decisions of a project that pass a <see cref="ProjectDecisionsQuery" />, standing and superseded apart, newest first by date decided, its withdrawn Recorded decisions that pass it, the last withdrawn first, and whether the caller may change the project.</summary>
/// <param name="Deciders">Everyone who decided one of the project's Decisions the caller may read, by name, whatever the query narrows.</param>
public sealed record ProjectDecisions(
    IReadOnlyList<ProjectDecisionEntry> Items,
    IReadOnlyList<PersonSummary> Deciders,
    bool HasMore,
    bool CanRecord,
    FoldedPage<ProjectDecisionEntry> Superseded,
    FoldedPage<RecordedDecisionSummary> Withdrawn)
{
    /// <summary>The Decisions with <paramref name="recorded" />, which is being recorded, in its place by date.</summary>
    public ProjectDecisions Recording(RecordedDecisionSummary recorded)
    {
        if (Items.Any(entry => entry.Recorded?.IsSavedFrom(recorded) == true))
            return this;

        int newer = Items.TakeWhile(entry => entry.DecidedOn > recorded.DecidedOn).Count();
        return this with { Items = [.. Items.Take(newer), ProjectDecisionEntry.From(recorded), .. Items.Skip(newer)] };
    }
}
