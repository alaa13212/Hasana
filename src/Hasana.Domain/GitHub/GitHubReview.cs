using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Reviews;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.GitHub;

/// <summary>An approval or change request given on GitHub during one round.</summary>
[Index(nameof(RoundId))]
public sealed class GitHubReview : IWorkRecord, IGitHubReview
{
    public const int MAX_NODE_ID_LENGTH = 100;
    public const int MAX_LOGIN_LENGTH = 100;

    public long Id { get; set; }

    public long RoundId { get; set; }

    /// <summary>GitHub's id of the review.</summary>
    [StringLength(MAX_NODE_ID_LENGTH)] public string NodeId { get; set; } = string.Empty;

    /// <summary>The GitHub name of the reviewer.</summary>
    [StringLength(MAX_LOGIN_LENGTH)] public string Login { get; set; } = string.Empty;

    public Verdict Kind { get; set; }

    public DateTimeOffset At { get; set; }

    public ReviewRound Round { get; set; } = null!;
}
