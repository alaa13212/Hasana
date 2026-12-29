using System.ComponentModel;
using Hasana.Application.Decisions;
using Hasana.Domain.Reviews;

// ReSharper disable UnusedAutoPropertyAccessor.Global -- an agent sends these fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>The answer an agent gives for its person to a Decision request.</summary>
public sealed record AgentDecisionAnswer
{
    [Description("The task the request is on.")]
    public required long TaskId { get; init; }

    [Description("The id of the Decision request, as get_task lists it.")]
    public required long DecisionRequestId { get; init; }

    [Description("The version of the request you read, as get_task gives it.")]
    public required int Version { get; init; }

    [Description("How it is answered.")]
    public required DecisionOutcome Outcome { get; init; }

    [Description("The id of the option picked, with OptionPicked only.")]
    public long? OptionId { get; init; }

    [Description("The person's words as Markdown. Needed for every outcome but OptionPicked.")]
    public string? Answer { get; init; }

    /// <summary>The form the person themselves would send.</summary>
    public DecideForm ToForm() => new()
    {
        TaskId = TaskId,
        DecisionRequestId = DecisionRequestId,
        Version = Version,
        Outcome = Outcome,
        OptionId = OptionId,
        Answer = Answer ?? string.Empty,
    };
}
