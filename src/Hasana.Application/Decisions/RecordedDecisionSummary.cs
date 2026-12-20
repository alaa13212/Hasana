using Hasana.Application.People;
using Hasana.Domain.Projects;

namespace Hasana.Application.Decisions;

/// <summary>A Recorded decision as a list shows it.</summary>
/// <param name="WithdrawnBy">Who withdrew it; null while it stands.</param>
/// <param name="FirstTask">The linked task a list names, one the reader may read when there is one, of <paramref name="TaskCount" />; null and 0 when the list names none.</param>
public sealed record RecordedDecisionSummary(
    long Id,
    long ProjectId,
    string What,
    DateOnly DecidedOn,
    IReadOnlyList<PersonSummary> Deciders,
    PersonSummary? WithdrawnBy = null,
    DateTimeOffset? WithdrawnAt = null,
    RecordedDecisionTaskView? FirstTask = null,
    int TaskCount = 0)
{
    /// <summary>Whether it was withdrawn.</summary>
    public bool IsWithdrawn => WithdrawnAt is not null;

    /// <summary>The summary of <paramref name="decision" />, read with its deciders and who withdrew it.</summary>
    public static RecordedDecisionSummary From(RecordedDecision decision) =>
        new(decision.Id, decision.ProjectId, decision.What, decision.DecidedOn, PersonSummary.ByName(decision.Deciders.Select(decider => decider.Person)),
            decision.WithdrawnBy is { } by ? PersonSummary.From(by) : null, decision.WithdrawnAt);

    /// <summary>The summary of <paramref name="decision" />, read with its deciders, who withdrew it and its links, naming its first task by <paramref name="taskOf" />.</summary>
    public static RecordedDecisionSummary From(RecordedDecision decision, Func<long, RecordedDecisionTaskView> taskOf) =>
        From(decision) with
        {
            FirstTask = decision.Tasks.Select(link => taskOf(link.TaskId)).OrderBy(task => task.IsPrivate).ThenBy(task => task.Id).FirstOrDefault(),
            TaskCount = decision.Tasks.Count,
        };
}
