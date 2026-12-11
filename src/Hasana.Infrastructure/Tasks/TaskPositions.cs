using System.Linq.Expressions;
using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

/// <summary>Finds the place a new task or subtask takes after those already in its list, counting from 1.</summary>
internal static class TaskPositions
{
    /// <summary>The place after the last task of <paramref name="section" />.</summary>
    public static Task<int> NextInSectionAsync(IQueryable<TaskHome> homes, SectionKey section, CancellationToken cancellationToken) =>
        NextAsync(homes.Where(home => home.ProjectId == section.ProjectId && home.SectionId == section.SectionId), home => home.Position, cancellationToken);

    /// <summary>The place after the last subtask of the task <paramref name="parentId" />.</summary>
    public static Task<int> NextSubtaskAsync(IQueryable<TaskItem> tasks, long parentId, CancellationToken cancellationToken) =>
        NextAsync(tasks.Where(task => task.ParentId == parentId), task => task.Position, cancellationToken);

    private static async Task<int> NextAsync<T>(IQueryable<T> items, Expression<Func<T, int>> position, CancellationToken cancellationToken) =>
        (await items.Select(position).Select(place => (int?)place).MaxAsync(cancellationToken) ?? 0) + 1;
}
