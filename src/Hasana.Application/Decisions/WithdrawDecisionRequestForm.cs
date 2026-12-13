namespace Hasana.Application.Decisions;

/// <summary>What withdrawing a Decision request asks: the task and which of its requests.</summary>
public sealed class WithdrawDecisionRequestForm
{
    public long TaskId { get; set; }

    public long DecisionRequestId { get; set; }
}
