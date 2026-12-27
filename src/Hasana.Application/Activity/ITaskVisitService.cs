using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Activity;

[RemoteService]
public interface ITaskVisitService
{
    /// <summary>Answers how much of a task's activity the caller had seen, and notes what they have seen by now when that is given, never less than before nor later than now; notes nothing for an agent. Refuses with <see cref="Refusal.UnknownTask" /> unless the caller may read the task.</summary>
    Task<TaskVisitView> VisitAsync(TaskVisitForm form, CancellationToken cancellationToken);
}
