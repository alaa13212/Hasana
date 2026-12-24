namespace Hasana.Infrastructure.Extensions;

/// <summary>A task and a tag, by their ids.</summary>
internal sealed record TaggedTask
{
    public long TaskId { get; init; }

    public long TagId { get; init; }
}
