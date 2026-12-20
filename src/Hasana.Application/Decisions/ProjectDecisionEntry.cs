namespace Hasana.Application.Decisions;

/// <summary>A Decision as a project lists it: a decided Decision request on one of its tasks, or one of its Recorded decisions; exactly one is set.</summary>
public sealed record ProjectDecisionEntry(ProjectDecision? Asked = null, RecordedDecisionSummary? Recorded = null)
{
    /// <summary>What sets the entry apart from every other entry of the list.</summary>
    public string Key => Asked is { } asked ? $"asked-{asked.RequestId}" : $"recorded-{Recorded!.Id}";
}
