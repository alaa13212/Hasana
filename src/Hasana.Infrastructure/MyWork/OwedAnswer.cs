using Hasana.Application.MyWork;

namespace Hasana.Infrastructure.MyWork;

/// <summary>A verdict or decision waited for on a task, with the date it is wanted by and when it was asked for.</summary>
internal sealed class OwedAnswer
{
    public required long TaskId { get; init; }

    public required OwedKind Kind { get; init; }

    public required DateOnly DueDate { get; init; }

    public required DateTimeOffset AskedAt { get; init; }
}
