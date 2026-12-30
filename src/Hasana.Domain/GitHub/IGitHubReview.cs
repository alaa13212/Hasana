using Hasana.Domain.Reviews;

namespace Hasana.Domain.GitHub;

/// <summary>An approval or change request somebody gave on GitHub.</summary>
public interface IGitHubReview
{
    /// <summary>The GitHub name of the reviewer.</summary>
    string Login { get; }

    Verdict Kind { get; }

    DateTimeOffset At { get; }
}
