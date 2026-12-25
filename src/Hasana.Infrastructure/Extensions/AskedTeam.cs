namespace Hasana.Infrastructure.Extensions;

/// <summary>A team that a task waits on for a review or a decision.</summary>
internal sealed record AskedTeam
{
    public long TaskId { get; init; }

    public long TeamId { get; init; }
}
