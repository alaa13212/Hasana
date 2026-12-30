namespace Hasana.Application.HomePages;

/// <summary>How many tasks a team has of each kind its numbers show.</summary>
public sealed class TeamTaskCounts
{
    public long TeamId { get; init; }

    public int Open { get; init; }

    public int Late { get; init; }

    public int Completed { get; init; }

    public int InIntake { get; init; }

    public int UnderReview { get; init; }

    /// <summary>How many of the tasks counted the reader cannot read.</summary>
    public int Hidden { get; init; }
}
