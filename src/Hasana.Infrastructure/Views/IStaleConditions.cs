using Hasana.Application.Filtering;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Views;

/// <summary>Finds the conditions of a filter that name something that is gone or that its reader may not read.</summary>
internal interface IStaleConditions
{
    /// <summary>
    ///     Sets <see cref="FilterCondition.IsUnavailable" /> on each condition of <paramref name="filter" /> naming a deactivated person, or a team, project, section, task, Tag, Form or
    ///     Custom field that is missing or left out by <paramref name="bounds" />, or any Template role, and clears it on the others. In a project, a condition that keeps the ids of
    ///     its Custom field and options is given their names of now, and is marked when one of them is gone.
    /// </summary>
    Task MarkAsync(FilterGroup? filter, ThingBounds bounds, CancellationToken cancellationToken);

    /// <summary>
    ///     As <see cref="MarkAsync" /> for each of <paramref name="filters" /> of the project template <paramref name="bounds" /> name, which has its own sections, Tags, Custom fields,
    ///     Template roles and Forms and no tasks: a condition naming a role is marked only when the template no longer has it.
    /// </summary>
    Task MarkInTemplateAsync(IEnumerable<FilterGroup> filters, TemplateBounds bounds, CancellationToken cancellationToken);
}

/// <summary>The project template whose filters are marked and what their reader may read.</summary>
internal readonly record struct TemplateBounds(ReadScope Scope, long TemplateId);
