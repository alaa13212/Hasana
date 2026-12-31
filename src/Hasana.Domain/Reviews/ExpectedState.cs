namespace Hasana.Domain.Reviews;

/// <summary>Where an Expected deliverable stands.</summary>
public enum ExpectedState
{
    /// <summary>Not handed over yet.</summary>
    Missing,

    /// <summary>Handed over.</summary>
    Delivered,

    /// <summary>No longer needed, for a reason somebody gave.</summary>
    NotNeeded,
}
