namespace Hasana.Domain.Reviews;

/// <summary>The link and the pull request address a deliverable is asked with; blank for none.</summary>
public readonly record struct CarriedValue(string Link, string PullRequestUrl)
{
    /// <summary>Whether it names a link.</summary>
    public bool HasLink => !string.IsNullOrWhiteSpace(Link);

    /// <summary>Whether it names a pull request address.</summary>
    public bool HasPullRequest => !string.IsNullOrWhiteSpace(PullRequestUrl);
}
