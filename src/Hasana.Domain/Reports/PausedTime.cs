using System.Linq.Expressions;
using Hasana.Domain.Tasks;

namespace Hasana.Domain.Reports;

/// <summary>A time a task's Due date was paused; without an end while it still is.</summary>
public readonly record struct PausedTime(long TaskId, DateTimeOffset From, DateTimeOffset? To)
{
    /// <summary>The time of a Due date pause.</summary>
    public static readonly Expression<Func<DueDatePause, PausedTime>> FROM_PAUSE = pause => new PausedTime(pause.TaskId, pause.PausedAt, pause.ResumedAt);
}
