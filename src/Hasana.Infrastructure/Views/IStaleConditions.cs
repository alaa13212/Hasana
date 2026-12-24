using Hasana.Application.Filtering;

namespace Hasana.Infrastructure.Views;

/// <summary>Finds the conditions of a filter that name something that is gone.</summary>
internal interface IStaleConditions
{
    /// <summary>
    ///     Sets <see cref="FilterCondition.IsUnavailable" /> on each condition of <paramref name="filter" /> naming a deactivated person,
    ///     a missing team, project, section or Tag, a Tag off the list of <paramref name="projectId" /> (any project's with null), or a Custom
    ///     field off it, and clears it on the others.
    /// </summary>
    Task MarkAsync(FilterGroup? filter, long? projectId, CancellationToken cancellationToken);

    /// <summary>As <see cref="MarkAsync" /> for each of <paramref name="filters" /> of the project template with <paramref name="templateId" />, which has its own sections, Tags and Custom fields and no tasks.</summary>
    Task MarkInTemplateAsync(IEnumerable<FilterGroup> filters, long templateId, CancellationToken cancellationToken);
}
