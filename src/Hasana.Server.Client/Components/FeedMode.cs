namespace Hasana.Server.Client.Components;

/// <summary>How much of a task's feed shows.</summary>
public enum FeedMode
{
    /// <summary>The comments, with only the main changes between them.</summary>
    Comments,

    /// <summary>The comments and every change.</summary>
    All,

    /// <summary>Only the reviews' rounds, verdicts, decisions and changes.</summary>
    Reviews,
}
