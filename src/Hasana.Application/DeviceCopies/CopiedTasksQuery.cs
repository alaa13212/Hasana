using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.DeviceCopies;

/// <summary>The tasks a device asks for at once to store copies of.</summary>
public sealed class CopiedTasksQuery
{
    /// <summary>The most tasks asked for at once.</summary>
    public const int MAX_COUNT = 10;

    [MaxCount(Refusal.TooManyCopiedItems, MAX_COUNT)]
    public List<long> TaskIds { get; set; } = [];
}
