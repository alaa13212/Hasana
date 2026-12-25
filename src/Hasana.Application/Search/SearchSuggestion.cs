using System.Linq.Expressions;
using Hasana.Domain;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Search;

/// <summary>A person, team, project, section, tag, task or Form a typed value may mean; <c>Detail</c> tells apart sections and tasks of one name by their project, and Forms by the team that owns theirs.</summary>
public sealed record SearchSuggestion(long Id, string Name, string? Detail = null)
{
    /// <summary>The suggestion of a task by its name alone, as the database reads it.</summary>
    public static readonly Expression<Func<TaskItem, SearchSuggestion>> FROM_TASK = task => new SearchSuggestion(task.Id, task.Name, null);

    /// <summary>The suggestion of a task with the name of its project when that is among <paramref name="readableProjects" />, as the database reads it.</summary>
    public static Expression<Func<TaskItem, SearchSuggestion>> FromTaskIn(IQueryable<long> readableProjects) => task =>
        new SearchSuggestion(task.Id, task.Name, readableProjects.Contains(task.ProjectId) ? task.Project.Name : null);

    /// <summary>The suggestion of <paramref name="item" />, told apart by <paramref name="detail" />.</summary>
    public static SearchSuggestion From(INamed item, string? detail) => new(item.Id, item.Name, detail);
}
