using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Tasks;

[RemoteService]
public interface ITaskCopyService
{
    /// <summary>
    ///     Makes a copy of a task and its subtasks right after it, all as open work, and answers its id, for whoever works on its owning team's projects. The copy leaves out
    ///     comments, Followers, the Repeat, reviews, decisions and dates that have passed; a task whose assignee the caller may not assign lands in their team's Intake.
    /// </summary>
    /// <remarks>Refuses with <see cref="Refusal.UnknownTask" />, <see cref="Refusal.ProjectChangeNotAllowed" />, <see cref="Refusal.TooManySubtasksToDuplicate" /> and <see cref="Refusal.TaskChangedMeanwhile" />.</remarks>
    Task<long> DuplicateAsync(DuplicateTaskForm form, CancellationToken cancellationToken);
}
