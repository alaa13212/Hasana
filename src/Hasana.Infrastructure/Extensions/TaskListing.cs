namespace Hasana.Infrastructure.Extensions;

/// <summary>A project a task is listed in, by its own home or by the home of a task above it.</summary>
internal sealed class TaskListing
{
    public long TaskId { get; init; }

    public long ProjectId { get; init; }
}
