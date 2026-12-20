using Hasana.Application.People;
using Hasana.Domain.Projects;

namespace Hasana.Application.Decisions;

/// <summary>A Recorded decision as a list shows it.</summary>
/// <param name="WithdrawnBy">Who withdrew it; null while it stands, as <paramref name="SupersededBy" /> is while nothing supersedes it.</param>
/// <param name="FirstTask">The linked task a list names, one the reader may read when there is one, of <paramref name="TaskCount" />; null and 0 when the list names none.</param>
public sealed record RecordedDecisionSummary(
    long Id,
    long ProjectId,
    string What,
    DateOnly DecidedOn,
    IReadOnlyList<PersonSummary> Deciders,
    PersonSummary? WithdrawnBy = null,
    DateTimeOffset? WithdrawnAt = null,
    SupersedingDecisionView? SupersededBy = null,
    RecordedDecisionTaskView? FirstTask = null,
    int TaskCount = 0)
{
    /// <summary>Whether it was withdrawn.</summary>
    public bool IsWithdrawn => WithdrawnAt is not null;

    /// <summary>Whether a newer Recorded decision supersedes it.</summary>
    public bool IsSuperseded => SupersededBy is not null;

    /// <summary>Whether it stands, a newer one supersedes it, or it was withdrawn, which counts over being superseded.</summary>
    public RecordedDecisionState State => IsWithdrawn ? RecordedDecisionState.Withdrawn
        : IsSuperseded ? RecordedDecisionState.Superseded
        : RecordedDecisionState.Standing;

    /// <summary>The summary of <paramref name="decision" />, read with its deciders, who withdrew it and the decisions that supersede it.</summary>
    public static RecordedDecisionSummary From(RecordedDecision decision) =>
        new(decision.Id, decision.ProjectId, decision.What, decision.DecidedOn, PersonSummary.ByName(decision.Deciders.Select(decider => decider.Person)),
            decision.WithdrawnBy is { } by ? PersonSummary.From(by) : null, decision.WithdrawnAt, SupersedingDecisionView.From(decision.SupersededBy));

    /// <summary>The summary of <paramref name="decision" />, read as <see cref="From(RecordedDecision)" /> needs, naming the first of the <paramref name="tasks" /> it links, each once as the reader sees it.</summary>
    public static RecordedDecisionSummary From(RecordedDecision decision, IReadOnlyList<RecordedDecisionTaskView> tasks) =>
        From(decision) with
        {
            FirstTask = tasks.OrderBy(task => task.IsHidden).ThenBy(task => task.Id).FirstOrDefault(),
            TaskCount = tasks.Count,
        };
}
