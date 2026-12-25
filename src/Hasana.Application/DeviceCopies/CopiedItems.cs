using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.DeviceCopies;

/// <summary>Tasks and projects a device keeps copies of, by their ids.</summary>
public sealed class CopiedItems
{
    /// <summary>The most tasks, and the most projects, asked about at once.</summary>
    public const int MAX_COUNT = 500;

    [MaxCount(Refusal.TooManyCopiedItems, MAX_COUNT)]
    public List<long> TaskIds { get; set; } = [];

    [MaxCount(Refusal.TooManyCopiedItems, MAX_COUNT)]
    public List<long> ProjectIds { get; set; } = [];
}
