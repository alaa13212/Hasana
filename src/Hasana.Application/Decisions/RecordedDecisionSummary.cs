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

    /// <summary>Whether the server has it, so that it can be opened.</summary>
    public bool IsSaved => Id > 0;

    /// <summary>The summary of what <paramref name="form" /> records, as it shows until the server answers, with what <paramref name="unsent" /> holds.</summary>
    public static RecordedDecisionSummary Unsent(RecordDecisionForm form, UnsentDecision unsent) => new(unsent.Id, form.ProjectId, form.What.Trim(), form.DecidedOn!.Value, unsent.Deciders);

    /// <summary>The summary with <paramref name="deciders" /> as who decided.</summary>
    public RecordedDecisionSummary DecidedBy(IReadOnlyList<PersonSummary> deciders) => this with { Deciders = deciders };

    /// <summary>The summary with <paramref name="date" /> as when it was decided.</summary>
    public RecordedDecisionSummary DecidedAt(DateOnly date) => this with { DecidedOn = date };

    /// <summary>The summary once <paramref name="person" /> withdrew it at <paramref name="moment" />.</summary>
    public RecordedDecisionSummary Withdrawn(PersonSummary? person, DateTimeOffset moment) => this with { WithdrawnBy = person, WithdrawnAt = moment };

    /// <summary>The summary once it is reinstated.</summary>
    public RecordedDecisionSummary Reinstated() => this with { WithdrawnBy = null, WithdrawnAt = null };

    /// <summary>Whether <paramref name="unsent" /> was saved as this one.</summary>
    public bool IsSavedFrom(RecordedDecisionSummary unsent) => IsSaved && What == unsent.What && DecidedOn == unsent.DecidedOn;

    /// <summary>The summary of <paramref name="decision" />, read with its deciders, who withdrew it and the decisions that supersede it.</summary>
    public static RecordedDecisionSummary From(RecordedDecision decision) =>
        new(decision.Id, decision.ProjectId, decision.What, decision.DecidedOn, PersonSummary.ByName(decision.Deciders.Select(decider => decider.Person)),
            decision.WithdrawnBy is { } by ? PersonSummary.From(by) : null, decision.WithdrawnAt, SupersedingDecisionView.From(decision));

    /// <summary>The summary of <paramref name="decision" />, read as <see cref="From(RecordedDecision)" /> needs, naming the first of the <paramref name="tasks" /> it links, each once as the reader sees it.</summary>
    public static RecordedDecisionSummary From(RecordedDecision decision, IReadOnlyList<RecordedDecisionTaskView> tasks) =>
        From(decision) with
        {
            FirstTask = tasks.OrderBy(task => task.IsHidden).ThenBy(task => task.Id).FirstOrDefault(),
            TaskCount = tasks.Count,
        };
}
