namespace Hasana.Infrastructure.Extensions;

/// <summary>A task and a tag, by their ids.</summary>
internal sealed record TaggedTask
{
    // ReSharper disable once UnusedAutoPropertyAccessor.Global -- comparing two reads it.
    public long TaskId { get; init; }

    public long TagId { get; init; }
}
