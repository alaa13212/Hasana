namespace Hasana.Application.Workload;

/// <summary>What opening a team's Workload asks.</summary>
public sealed class TeamWorkloadQuery
{
    /// <summary>The weeks a Workload shows until another number is asked.</summary>
    public const int DEFAULT_WEEKS = 8;

    /// <summary>The most weeks one read covers.</summary>
    public const int MAX_WEEKS = 26;

    public long TeamId { get; set; }

    /// <summary>A day of the first week shown; null for the current week.</summary>
    public DateOnly? From { get; set; }

    public int Weeks { get; set; } = DEFAULT_WEEKS;
}
