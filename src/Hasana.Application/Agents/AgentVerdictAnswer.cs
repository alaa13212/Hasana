using System.ComponentModel;
using Hasana.Application.Reviews;
using Hasana.Domain.Reviews;

// ReSharper disable UnusedAutoPropertyAccessor.Global -- an agent sends these fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>The verdict an agent gives for its person on one round of a deliverable.</summary>
public sealed record AgentVerdictAnswer
{
    [Description("The task under review.")]
    public required long TaskId { get; init; }

    [Description("The id of the deliverable, as get_task lists it.")]
    public required long DeliverableId { get; init; }

    [Description("The round you read, as get_task gives it.")]
    public required int Round { get; init; }

    [Description("The revision of the round you read, as get_task gives it.")]
    public required int Revision { get; init; }

    [Description("The verdict to give.")]
    public required Verdict Verdict { get; init; }

    [Description("The person's words as Markdown. Needed for every verdict but Approve.")]
    public string? Comment { get; init; }

    [Description("Whether it takes the place of the verdict the person gave before on this round; false for a first verdict or an added comment. A Comment then takes that verdict back.")]
    public bool IsChange { get; init; }

    /// <summary>The form the person themselves would send.</summary>
    public VerdictForm ToForm() => new()
    {
        TaskId = TaskId,
        DeliverableId = DeliverableId,
        Round = Round,
        Revision = Revision,
        Verdict = Verdict,
        IsChange = IsChange,
        Comment = Comment ?? string.Empty,
    };
}
