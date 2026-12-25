namespace Hasana.Server.Client.Drafts;

/// <summary>How long drafts wait.</summary>
public static class DraftPause
{
    /// <summary>How long after the last change a draft is saved.</summary>
    public static readonly TimeSpan IDLE = TimeSpan.FromMilliseconds(1500);
}
