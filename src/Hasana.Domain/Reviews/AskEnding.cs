namespace Hasana.Domain.Reviews;

/// <summary>How an ask ended.</summary>
public enum AskEnding
{
    /// <summary>Whoever was asked answered.</summary>
    Answered,

    /// <summary>Their answer was no longer needed, the task was closed, they were deactivated or it became their own work, before they gave one.</summary>
    Settled,

    /// <summary>The review was cancelled, the Decision request withdrawn or the status set by hand.</summary>
    Cancelled,

    /// <summary>The team routed it to a person.</summary>
    Routed,

    /// <summary>The reviewer handed it to a teammate.</summary>
    HandedOver,

    /// <summary>The reviewer declined to review.</summary>
    Declined,

    /// <summary>Someone else was asked instead, the deliverable was removed or its pull request made a draft.</summary>
    TakenBack,
}
