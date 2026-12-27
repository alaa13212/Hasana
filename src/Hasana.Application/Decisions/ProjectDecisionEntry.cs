using System.Text.Json.Serialization;

namespace Hasana.Application.Decisions;

/// <summary>A Decision as a project lists it: a decided Decision request on one of its tasks, or one of its Recorded decisions; exactly one is set.</summary>
public sealed record ProjectDecisionEntry
{
    /// <summary>The decided Decision request; null for a Recorded decision.</summary>
    public ProjectDecision? Asked { get; }

    /// <summary>The Recorded decision; null for a decided Decision request.</summary>
    public RecordedDecisionSummary? Recorded { get; }

    /// <summary>What sets the entry apart from every other entry of the list.</summary>
    public string Key => Asked is { } asked ? $"asked-{asked.RequestId}" : $"recorded-{Recorded!.Id}";

    /// <summary>The day it was decided.</summary>
    [JsonIgnore]
    public DateOnly DecidedOn => Recorded?.DecidedOn ?? DateOnly.FromDateTime(Asked!.DecidedAt.UtcDateTime);

    [JsonConstructor]
    private ProjectDecisionEntry(ProjectDecision? asked, RecordedDecisionSummary? recorded)
    {
        Asked = asked;
        Recorded = recorded;
    }

    /// <summary>The entry of a decided Decision request.</summary>
    public static ProjectDecisionEntry From(ProjectDecision asked) => new(asked, null);

    /// <summary>The entry of a Recorded decision.</summary>
    public static ProjectDecisionEntry From(RecordedDecisionSummary recorded) => new(null, recorded);
}
