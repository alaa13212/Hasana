using Hasana.Application.Filtering;

namespace Hasana.Infrastructure.Views;

/// <summary>Finds the conditions of a filter that name something that is gone.</summary>
internal interface IStaleConditions
{
    /// <summary>
    ///     Sets <see cref="FilterCondition.IsUnavailable" /> on each condition of <paramref name="filter" /> naming a deactivated person, a missing team, project or section, or a Tag
    ///     or Custom field off the list of <paramref name="projectId" /> (any project's with null), and clears it on the others. In a project, a condition that keeps the ids of its
    ///     Custom field and options is given their names of now, and is marked when one of them is gone.
    /// </summary>
    Task MarkAsync(FilterGroup? filter, long? projectId, CancellationToken cancellationToken);

    /// <summary>As <see cref="MarkAsync" /> for each of <paramref name="filters" /> of the project template with <paramref name="templateId" />, which has its own sections, Tags and Custom fields and no tasks.</summary>
    Task MarkInTemplateAsync(IEnumerable<FilterGroup> filters, long templateId, CancellationToken cancellationToken);
}
