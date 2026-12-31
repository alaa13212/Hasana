namespace Hasana.Domain.Reviews;

/// <summary>Where an Expected deliverable stands.</summary>
public enum ExpectedState
{
    /// <summary>Not handed over yet, or its Deliverable was rejected or its review cancelled.</summary>
    Missing,

    /// <summary>Handed over, and approved when a review decides it.</summary>
    Delivered,

    /// <summary>No longer needed, for a reason somebody gave.</summary>
    NotNeeded,

    /// <summary>Its Deliverable waits for its review; it counts as missing.</summary>
    InReview,

    /// <summary>The review of its Deliverable asks for changes; it counts as missing.</summary>
    SentBack,
}
