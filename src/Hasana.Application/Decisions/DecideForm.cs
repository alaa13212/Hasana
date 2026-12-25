using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Decisions;

/// <summary>What a decider records: the request, the version they read, the outcome, the option picked and their words.</summary>
public sealed class DecideForm
{
    public long TaskId { get; set; }

    public long DecisionRequestId { get; set; }

    /// <summary>The version of the request on the decider's screen; an answer to another version is refused.</summary>
    public int Version { get; set; }

    [DefinedValue(Refusal.UnknownDecisionOutcome)]
    public DecisionOutcome Outcome { get; set; }

    [Chosen(Refusal.UnknownOption, When = nameof(IsPick))]
    public long? OptionId { get; set; }

    /// <summary>The decider's words as Markdown.</summary>
    [NotBlank(Refusal.MissingDecisionComment, Unless = nameof(IsPick))]
    [MaxTextLength(Refusal.DecisionCommentTooLong, DecisionRound.MAX_TYPED_ANSWER_LENGTH)]
    public string Answer { get; set; } = string.Empty;

    /// <summary>Whether an option is picked, the one outcome that needs no words.</summary>
    public bool IsPick => Outcome == DecisionOutcome.OptionPicked;
}
