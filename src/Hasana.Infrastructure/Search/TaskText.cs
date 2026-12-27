namespace Hasana.Infrastructure.Search;

/// <summary>One text of a task that search looks in, as it was written and folded.</summary>
internal sealed class TaskText
{
    public long TaskId { get; init; }

    public string SearchText { get; init; } = string.Empty;

    public string Text { get; init; } = string.Empty;
}
