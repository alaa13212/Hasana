using Hasana.Domain.Activity;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Activity;

/// <summary>Writes a task's activity history.</summary>
internal interface IActivityLog
{
    /// <summary>Adds an entry for a change the caller makes to <paramref name="task" /> now, saved with the next save.</summary>
    void Record(TaskItem task, ActivityChange change);
}
