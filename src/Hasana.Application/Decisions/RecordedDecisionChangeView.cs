using Hasana.Application.People;
using Hasana.Domain.Projects;

namespace Hasana.Application.Decisions;

/// <summary>An entry of a Recorded decision's history, with what an edit changed; the <c>From</c> and task parts are empty for any other entry.</summary>
/// <param name="HasWhyBefore">Whether an edit changed a why that said something, which the reader asks for when they want to see it.</param>
/// <param name="Unlinked">The tasks an edit stopped linking, as <paramref name="Linked" /> holds those it linked, and <paramref name="Unsuperseded" /> and <paramref name="Superseded" /> the decisions.</param>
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
    IReadOnlyList<RecordedDecisionTaskView>? Unlinked = null,
    IReadOnlyList<SupersededDecisionView>? Superseded = null,
    IReadOnlyList<SupersededDecisionView>? Unsuperseded = null)
{
    /// <summary>The view of <paramref name="change" />, read with its actor, naming each task and decision it changes by <paramref name="names" />.</summary>
    public static RecordedDecisionChangeView From(RecordedDecisionChange change, RecordedDecisionChangeNames names) =>
        new(change.Id, change.Kind, PersonSummary.Of(change.Actor, change.IsByAgent), change.At, change.FromWhat, change.FromWhy is { Length: > 0 }, change.FromDecidedOn,
            change.FromDeciders?.Split(RecordedDecisionChange.NAME_SEPARATOR, StringSplitOptions.RemoveEmptyEntries), change.AttachmentName,
            change.LinkedTaskIds.Select(names.TaskOf).ToList(), change.UnlinkedTaskIds.Select(names.TaskOf).ToList(),
            [.. change.SupersededDecisionIds.Select(names.Earlier.OfDecision), .. change.SupersededRequestIds.Select(names.Earlier.OfRequest)],
            [.. change.UnsupersededDecisionIds.Select(names.Earlier.OfDecision), .. change.UnsupersededRequestIds.Select(names.Earlier.OfRequest)]);
}
