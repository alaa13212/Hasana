using Hasana.Domain.Reviews;

namespace Hasana.Domain.GitHub;

/// <summary>An approval or change request that stands on a pull request on GitHub, as last read.</summary>
public sealed class StandingReview : IGitHubReview
{
    /// <summary>The GitHub name of the reviewer.</summary>
    public string Login { get; set; } = string.Empty;

    public Verdict Kind { get; set; }

    public DateTimeOffset At { get; set; }
}
