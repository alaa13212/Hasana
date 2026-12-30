using Hasana.Application.People;
using Hasana.Domain.Activity;
using Hasana.Domain.Extensions;
using Hasana.Domain.Tasks;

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
    long? ReasonTaskId = null) : IActivityEntry
{
    /// <summary>The id of the entry.</summary>
    public long Id { get; init; }

    /// <summary>The value of a Custom field that the change replaced; null for none and for any other kind.</summary>
    public string? Replaced { get; init; }

    /// <summary>The kind of the Custom field whose values the entry holds; null for any other kind.</summary>
    public CustomFieldKind? ValueKind { get; init; }

    /// <summary>The id of the team, project or task the entry names, when the reader may open its page; null otherwise.</summary>
    public long? OpenTargetId { get; init; }

    /// <summary>The id of the project it names; null for none.</summary>
    public long? ProjectId { get; init; }

    /// <summary>The id of the other task it names, when the reader may read that; null otherwise.</summary>
    public long? RelatedTaskId { get; init; }

    /// <summary>Whose change started the Rule that made this one, Hasana for a day that came, when the reader may know the Rule by name; null otherwise.</summary>
    public ActorSummary? SetOffBy { get; init; }

    /// <summary>The view of <paramref name="entry" />, which needs its actor, Rule and whoever set that off loaded, with what <paramref name="readout" /> read beside it.</summary>
    public static ActivityView Of(TaskActivity entry, ActivityReadout readout) =>
        new(ActorSummary.OfEntry(entry, readout.IsRuleKnown),
            entry.At,
            entry.Kind,
            entry.From,
            entry.To,
            readout.Target is null ? null : PersonSummary.From(readout.Target),
            entry.Reason,
            readout.RevisionId,
            entry.Kind.Target() == ActivityTarget.ReasonTask && entry.Reason is not null ? entry.TargetId : null)
        {
            Id = entry.Id,
            Replaced = entry.Replaced,
            ValueKind = entry.ValueKind,
            OpenTargetId = readout.IsTargetOpen ? entry.TargetId : null,
            ProjectId = entry.Kind.Target() == ActivityTarget.Project ? entry.TargetId : null,
            RelatedTaskId = entry.Kind.Target() == ActivityTarget.RelatedTask && entry.To is not null ? entry.TargetId : null,
            SetOffBy = readout.IsRuleKnown && entry.SetOffByKind is { } kind ? ActorSummary.Of(entry.SetOffBy, kind) : null,
        };
}
