using Hasana.Application.Refusals;
using Hasana.Application.Selections;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Selections;

/// <summary>Reads the tasks of a Selection, in the same queries however many there are; only <see cref="FindReadableAsync" /> reads a single one.</summary>
internal interface ISelectionReader
{
    /// <summary>The tasks with <paramref name="taskIds" /> as they stand for the caller.</summary>
    Task<SelectedTasks> ReadAsync(IReadOnlyList<long> taskIds, CancellationToken cancellationToken);

    /// <summary>The task with <paramref name="taskId" /> and its project, tracked, once <see cref="ReadAsync" /> found it readable.</summary>
    Task<TaskItem> FindReadableAsync(long taskId, CancellationToken cancellationToken);

    /// <summary>The tasks with <paramref name="taskIds" /> and their projects, tracked, by id, once <see cref="ReadAsync" /> found them readable.</summary>
    Task<IReadOnlyList<TaskItem>> FindAllReadableAsync(IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken);

    /// <summary>What the caller may do to the tasks.</summary>
    Task<SelectedRights> ReadRightsAsync(SelectedTasks tasks, CancellationToken cancellationToken);

    /// <summary>The projects the tasks are in.</summary>
    Task<SelectedProjects> ReadProjectsAsync(SelectedTasks tasks, CancellationToken cancellationToken);

    /// <summary>The Custom fields on the lists of the projects with <paramref name="projectIds" />, by project name and then as each lists them.</summary>
    Task<IReadOnlyList<SelectionField>> ReadFieldsAsync(IReadOnlyList<long> projectIds, CancellationToken cancellationToken);

    /// <summary>
    ///     The ids of the tasks that have the value <paramref name="answer" /> gives already, on a project's field they can be given; refuses with <see cref="Refusal.UnknownField" /> a
    ///     field of a project the caller may not read.
    /// </summary>
    Task<IReadOnlySet<long>> FindAtValueAsync(SelectedTasks tasks, FieldAnswerFormBase answer, CancellationToken cancellationToken);

    /// <summary>How the reviews and Decision requests of the tasks the caller may read stand.</summary>
    Task<SelectedReviews> ReadReviewsAsync(SelectedTasks tasks, CancellationToken cancellationToken);

    /// <summary>The tags the caller sees on the tasks and those they can take.</summary>
    Task<SelectedTags> ReadTagsAsync(SelectedTasks tasks, CancellationToken cancellationToken);

    /// <summary>The names and paths of the tasks the caller may read, in their order.</summary>
    Task<IReadOnlyList<SelectedTaskLink>> ReadLinksAsync(SelectedTasks tasks, CancellationToken cancellationToken);

    /// <summary>The ids of the tasks the caller may read that wait on an open task by finish to start, one the caller may not read included.</summary>
    Task<IReadOnlySet<long>> ReadWaitingIdsAsync(SelectedTasks tasks, CancellationToken cancellationToken);

    /// <summary>How many of the tasks the caller may read they follow.</summary>
    Task<int> CountFollowedAsync(SelectedTasks tasks, CancellationToken cancellationToken);

    /// <summary>The ids of the tasks that are below another of them, at any depth.</summary>
    Task<IReadOnlySet<long>> FindCoveredIdsAsync(SelectedTasks tasks, CancellationToken cancellationToken);

    /// <summary>What deleting the tasks takes with it.</summary>
    Task<SelectedRemoval> ReadRemovalAsync(SelectedTasks tasks, CancellationToken cancellationToken);
}
