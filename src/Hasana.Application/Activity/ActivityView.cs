using Hasana.Application.People;
using Hasana.Domain.Activity;
using Hasana.Domain.Extensions;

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
    /// <summary>The view of <paramref name="entry" />, which needs its actor loaded, with what <paramref name="readout" /> read beside it.</summary>
    public static ActivityView Of(TaskActivity entry, ActivityReadout readout) =>
        new(PersonSummary.Of(entry.Actor, entry.IsByAgent),
            entry.At,
            entry.Kind,
            entry.From,
            entry.To,
            readout.Target is null ? null : PersonSummary.From(readout.Target),
            entry.Reason,
            readout.RevisionId,
            entry.IsByGitHub,
            entry.Kind.Target() == ActivityTarget.ReasonTask && entry.Reason is not null ? entry.TargetId : null);
}
