namespace Hasana.Application.Decisions;

/// <summary>What withdrawing a Decision request asks: the task and which of its requests.</summary>
public sealed class WithdrawDecisionForm
{
    public long TaskId { get; set; }

    public long DecisionId { get; set; }
}
