using Hasana.Application.People;
using Hasana.Domain.Activity;
using Hasana.Domain.Extensions;
using Hasana.Domain.People;

namespace Hasana.Application.Activity;

/// <summary>One entry of a task's activity history, with who made the change, the person it assigned the task to, and any reason.</summary>
/// <param name="RevisionId">The id to ask <see cref="ITaskActivityService.GetDescriptionChangesAsync" /> by, when the entry is a description change that kept what it changed.</param>
/// <param name="ReasonTaskId">The id of the task named as the reason, when the reader may read it.</param>
public sealed record ActivityView(
    ActorSummary Actor,
    DateTimeOffset At,
    ActivityKind Kind,
    string? From,
    string? To,
    PersonSummary? Target,
    string? Reason = null,
    long? RevisionId = null,
    long? ReasonTaskId = null)
{
    /// <summary>Whose change started the Rule that made this one, when the reader may know the Rule by name; null otherwise.</summary>
    public ActorSummary? SetOffBy { get; init; }

    /// <summary>The view of <paramref name="entry" />, which needs its actor, Rule and whoever set that off loaded, with what <paramref name="readout" /> read beside it.</summary>
    public static ActivityView Of(TaskActivity entry, ActivityReadout readout) =>
        new(entry.ActorKind == ActorKind.Rule ? ActorSummary.OfRule(readout.IsRuleKnown ? entry.Rule : null) : ActorSummary.Of(entry.Actor, entry.ActorKind),
            entry.At,
            entry.Kind,
            entry.From,
            entry.To,
            readout.Target is null ? null : PersonSummary.From(readout.Target),
            entry.Reason,
            readout.RevisionId,
            entry.Kind.Target() == ActivityTarget.ReasonTask && entry.Reason is not null ? entry.TargetId : null)
        {
            SetOffBy = readout.IsRuleKnown && entry.SetOffByKind is { } kind ? ActorSummary.Of(entry.SetOffBy, kind) : null,
        };
}
