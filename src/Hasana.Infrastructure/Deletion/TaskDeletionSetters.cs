using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore.Query;

namespace Hasana.Infrastructure.Deletion;

/// <summary>The columns a bulk update sets when tasks are deleted or brought back.</summary>
internal static class TaskDeletionSetters
{
    /// <summary>Marks tasks as brought back.</summary>
    public static void Clear(UpdateSettersBuilder<TaskItem> setters) =>
        setters.SetProperty(task => task.DeletedAt, (DateTimeOffset?)null).SetProperty(task => task.DeletedById, (long?)null)
            .SetProperty(task => task.DeletedWithTaskId, (long?)null).SetProperty(task => task.DeletedWithProjectId, (long?)null);
}
