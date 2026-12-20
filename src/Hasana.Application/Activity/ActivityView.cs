using Hasana.Application.People;
using Hasana.Domain.Activity;
using Hasana.Domain.Extensions;
using Hasana.Domain.People;

namespace Hasana.Application.Activity;

/// <summary>One entry of a task's activity history, with who made the change, the person it assigned the task to, and any reason.</summary>
/// <param name="RevisionId">The id to ask <see cref="ITaskActivityService.GetDescriptionChangesAsync" /> by, when the entry is a description change that kept what it changed.</param>
/// <param name="ReasonTaskId">The id of the task named as the reason, when the reader may read it.</param>
public sealed record ActivityView(
    PersonSummary Actor,
    DateTimeOffset At,
    ActivityKind Kind,
    string? From,
    string? To,
    PersonSummary? Target,
    string? Reason = null,
    long? RevisionId = null,
    bool IsByGitHub = false,
    long? ReasonTaskId = null)
{
    /// <summary>
    ///     The view of <paramref name="entry" />, which needs its actor loaded, naming <paramref name="target" /> when the entry assigns the task to a person,
    ///     before any description revision is added.
    /// </summary>
    public static ActivityView Of(TaskActivity entry, Person? target) =>
        new(PersonSummary.Of(entry.Actor, entry.IsByAgent),
            entry.At,
            entry.Kind,
            entry.From,
            entry.To,
            target is null ? null : PersonSummary.From(target),
            entry.Reason,
            IsByGitHub: entry.IsByGitHub,
            ReasonTaskId: entry.Kind.Target() == ActivityTarget.ReasonTask && entry.Reason is not null ? entry.TargetId : null);
}
