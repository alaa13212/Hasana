using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Hasana.Domain.Reviews;

/// <summary>A team's own words for the verdicts of a Work review, empty for Hasana's, and whether Reject is left out.</summary>
[ComplexType]
public sealed record VerdictNames
{
    public const int MAX_NAME_LENGTH = 50;

    /// <summary>Hasana's own verdicts, Reject among them.</summary>
    public static VerdictNames Standard => new();

    [StringLength(MAX_NAME_LENGTH)] public string Approve { get; set; } = string.Empty;

    [StringLength(MAX_NAME_LENGTH)] public string RequestChanges { get; set; } = string.Empty;

    [StringLength(MAX_NAME_LENGTH)] public string Reject { get; set; } = string.Empty;

    public bool IsRejectHidden { get; set; }

    /// <summary>The team's word for <paramref name="verdict" />; empty where Hasana's stands.</summary>
    public string Of(Verdict verdict) => verdict switch
    {
        Verdict.Approve => Approve,
        Verdict.RequestChanges => RequestChanges,
        Verdict.Reject => Reject,
        _ => string.Empty,
    };
}
