using Hasana.Domain;

namespace Hasana.Application.Rules;

/// <summary>The task a Rule ran on, as one reader may know it.</summary>
/// <param name="IsDeleted">Whether the task was deleted; its name is null then.</param>
/// <param name="IsReadable">Whether the reader may read the task, or might before it was deleted.</param>
public readonly record struct RuleRunTask(long Id, string? Name, long? PageProjectId, bool IsDeleted, bool IsReadable)
{
    /// <summary>A task the reader may not read.</summary>
    public static readonly RuleRunTask PRIVATE = default;

    /// <summary><paramref name="task" />, which the reader may read, on the page of the project with <paramref name="pageProjectId" />; null for none.</summary>
    public static RuleRunTask Readable(INamed task, long? pageProjectId) => new(task.Id, task.Name, pageProjectId, false, true);

    /// <summary>The deleted task with <paramref name="id" />, which the reader might read before.</summary>
    public static RuleRunTask Deleted(long id) => new(id, null, null, true, true);
}
