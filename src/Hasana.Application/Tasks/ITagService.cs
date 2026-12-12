using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Tasks;

[RemoteService]
public interface ITagService
{
    /// <summary>The tags on a project's list, ordered by name; refuses with <see cref="Refusal.UnknownProject" />.</summary>
    Task<IReadOnlyList<ProjectTagView>> GetProjectTagsAsync(long projectId, CancellationToken cancellationToken);

    /// <summary>
    ///     Adds a tag to a project's list, making the tag when the workspace has none by that name, ignoring case; adding twice changes
    ///     nothing. For whoever may change the project.
    /// </summary>
    Task CreateTagAsync(NewProjectTagForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Renames and recolours a tag in every project that lists it, for whoever may change one of them; refuses with
    ///     <see cref="Refusal.UnknownTag" />, <see cref="Refusal.MissingTagName" /> or <see cref="Refusal.DuplicateTagName" />.
    /// </summary>
    Task EditTagAsync(EditTagForm form, CancellationToken cancellationToken);

    /// <summary>Takes a tag off a project's list, for whoever may change the project; tasks keep it, hidden.</summary>
    Task RemoveProjectTagAsync(ProjectTagForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     The tags listed by the projects of the task's top-level task that the caller may read, and the project a new one goes to:
    ///     the one the task was opened from, else the owning one, whichever the caller may change first. Under the rule of editing the task.
    /// </summary>
    Task<TaskTagChoices> GetTaskTagChoicesAsync(TaskTagQuery query, CancellationToken cancellationToken);

    /// <summary>Puts an offered tag on a task, under the rule of editing the task; refuses with <see cref="Refusal.UnknownTag" />.</summary>
    Task AddTagAsync(AddTagForm form, CancellationToken cancellationToken);

    /// <summary>
    ///     Adds a tag by name to the project <see cref="GetTaskTagChoicesAsync" /> answers and to the task; refuses with
    ///     <see cref="Refusal.ProjectChangeNotAllowed" /> when there is none, and <see cref="Refusal.MissingTagName" />.
    /// </summary>
    Task AddNewTagAsync(NewTaskTagForm form, CancellationToken cancellationToken);

    /// <summary>Takes an offered tag off a task, under the same rule as <see cref="AddTagAsync" />.</summary>
    Task RemoveTagAsync(RemoveTagForm form, CancellationToken cancellationToken);
}
