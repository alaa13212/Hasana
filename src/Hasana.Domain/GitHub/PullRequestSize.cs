namespace Hasana.Domain.GitHub;

/// <summary>How much a pull request changes: the lines it adds and removes, and the files it touches.</summary>
public sealed record PullRequestSize(int Additions, int Deletions, int ChangedFiles);
