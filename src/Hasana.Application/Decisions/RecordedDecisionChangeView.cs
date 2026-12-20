using Hasana.Application.People;
using Hasana.Domain.Projects;

namespace Hasana.Application.Decisions;

/// <summary>An entry of a Recorded decision's history, with what an edit changed; the <c>From</c> and task parts are empty for any other entry.</summary>
/// <param name="HasWhyBefore">Whether an edit changed a why that said something, which the reader asks for when they want to see it.</param>
/// <param name="Unlinked">The tasks an edit stopped linking, as <paramref name="Linked" /> holds those it linked.</param>
public sealed record RecordedDecisionChangeView(
    long Id,
    RecordedDecisionChangeKind Kind,
    PersonSummary Actor,
    DateTimeOffset At,
    string? FromWhat = null,
    bool HasWhyBefore = false,
    DateOnly? FromDecidedOn = null,
    IReadOnlyList<string>? FromDeciders = null,
    string? AttachmentName = null,
    IReadOnlyList<RecordedDecisionTaskView>? Linked = null,
    IReadOnlyList<RecordedDecisionTaskView>? Unlinked = null)
{
    /// <summary>The view of <paramref name="change" />, read with its actor, naming each task it links or unlinks by <paramref name="taskOf" />.</summary>
    public static RecordedDecisionChangeView From(RecordedDecisionChange change, Func<long, RecordedDecisionTaskView> taskOf) =>
        new(change.Id, change.Kind, PersonSummary.Of(change.Actor, change.IsByAgent), change.At, change.FromWhat, change.FromWhy is { Length: > 0 }, change.FromDecidedOn,
            change.FromDeciders?.Split(RecordedDecisionChange.NAME_SEPARATOR, StringSplitOptions.RemoveEmptyEntries), change.AttachmentName,
            change.LinkedTaskIds.Select(taskOf).ToList(), change.UnlinkedTaskIds.Select(taskOf).ToList());
}
