namespace Hasana.Application.Filtering;

/// <summary>Where a task's Work review stands.</summary>
public enum ReviewState
{
    /// <summary>Nobody asked for a Work review.</summary>
    NotAsked,

    /// <summary>Waiting for verdicts.</summary>
    Waiting,

    ChangesRequested,

    Rejected,

    Approved,

    /// <summary>Its pending rounds were ended before it was decided.</summary>
    Withdrawn,
}
