using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

internal static class DeletionQueryExtensions
{
    /// <summary>The deleted tasks, whatever deleted them, that no deletion of another task or of a project took along: the ones with a row of their own on the deleted list.</summary>
    public static IQueryable<TaskItem> DeletedOnTheirOwn(this IQueryable<TaskItem> tasks) =>
        tasks.IgnoreQueryFilters().Where(task => task.DeletedAt != null && task.DeletedWithTaskId == null && task.DeletedWithProjectId == null);
}
