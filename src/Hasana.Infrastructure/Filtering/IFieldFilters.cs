using System.Linq.Expressions;
using Hasana.Application.Filtering;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Filtering;

/// <summary>The conditions on people, teams, projects, sections, tags, Forms and Custom fields.</summary>
internal interface IFieldFilters
{
    /// <summary>The tasks with one of the named ids in the field of <paramref name="condition" />, or with any there when it asks for a value.</summary>
    Expression<Func<TaskItem, bool>> Choice(FilterCondition condition, FilterRun run);

    /// <summary>The tasks whose value of the named Custom field passes <paramref name="condition" />; null while it misses its value.</summary>
    Expression<Func<TaskItem, bool>>? CustomField(FilterCondition condition, FilterRun run);
}
