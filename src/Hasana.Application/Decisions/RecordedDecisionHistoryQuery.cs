namespace Hasana.Application.Decisions;

/// <summary>Which page of a Recorded decision's history to read.</summary>
public sealed class RecordedDecisionHistoryQuery
{
    public long RecordedDecisionId { get; set; }

    /// <summary>The id of the earliest entry already read, whose earlier entries come next; null for the newest page.</summary>
    public long? BeforeChangeId { get; set; }
}
