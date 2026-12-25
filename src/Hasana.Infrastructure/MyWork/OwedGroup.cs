using Hasana.Application.MyWork;

namespace Hasana.Infrastructure.MyWork;

/// <summary>The answers of one kind owed on a task: how many, and the soonest date one is wanted by; null for none.</summary>
internal sealed class OwedGroup
{
    public required long TaskId { get; init; }

    public required OwedKind Kind { get; init; }

    public required int Count { get; init; }

    public required DateOnly? DueDate { get; init; }
}
