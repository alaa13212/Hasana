using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Domain.Projects;

namespace Hasana.Infrastructure.Filtering;

/// <summary>Counts the tasks a project's page would show with each value of a field.</summary>
internal interface IValueCounter
{
    /// <summary>The counts <paramref name="form" /> asks for on the page of <paramref name="project" />. Refuses with <see cref="Refusal.InvalidFilter" />.</summary>
    Task<FilterValueCounts> CountAsync(Project project, ValueCountForm form, CancellationToken cancellationToken);
}
