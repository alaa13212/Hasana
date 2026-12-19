namespace Hasana.Domain.Import;

/// <summary>Where a load of the Raw crawl into Hasana stands.</summary>
public enum ImportLoadState
{
    Running,

    /// <summary>Everything it loads is in Hasana.</summary>
    Finished,

    /// <summary>It broke off, and everything it had added was removed.</summary>
    Failed,

    /// <summary>A workspace admin stopped it, and everything it had added was removed.</summary>
    Stopped,
}
