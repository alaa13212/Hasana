using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Hasana.Domain.Reviews;

/// <summary>A team's own words for sending a Decision request back and declining it, empty for Hasana's, and whether declining is left out.</summary>
[ComplexType]
public sealed record DecisionNames
{
    /// <summary>Hasana's own words, declining among the decisions.</summary>
    public static DecisionNames Standard => new();

    [StringLength(VerdictNames.MAX_NAME_LENGTH)] public string RevisionAsked { get; set; } = string.Empty;

    [StringLength(VerdictNames.MAX_NAME_LENGTH)] public string Declined { get; set; } = string.Empty;

    public bool IsDeclineHidden { get; set; }

    /// <summary>The team's word for <paramref name="outcome" />; empty where Hasana's stands.</summary>
    public string Of(DecisionOutcome outcome) => outcome switch
    {
        DecisionOutcome.RevisionAsked => RevisionAsked,
        DecisionOutcome.Declined => Declined,
        _ => string.Empty,
    };
}
