using Hasana.Domain.Projects;

namespace Hasana.Infrastructure.Visibility;

/// <summary>Tells who may read a task.</summary>
internal interface ITaskReaders
{
    /// <summary>Those of <paramref name="personIds" /> who may not read the task with <paramref name="taskId" />.</summary>
    Task<IReadOnlySet<long>> FindOutsidersAsync(long[] personIds, long taskId, CancellationToken cancellationToken);

    /// <summary>Whether listing the task with <paramref name="taskId" /> in <paramref name="project" /> lets anyone read it and its subtasks who may not now, or who reads it only for a subtask they follow.</summary>
    Task<bool> WouldGainReadersAsync(long taskId, Project project, CancellationToken cancellationToken);
}
