using System.Linq.Expressions;
using Hasana.Application.Refusals;
using Hasana.Domain.Projects;

namespace Hasana.Infrastructure.Filtering;

/// <summary>Turns a filter of projects into the test the database runs on projects.</summary>
internal interface IProjectFiltering
{
    /// <summary>
    ///     The projects that pass the filter of projects of <paramref name="request" />, to be applied on top of what the reader may read; null when it asks nothing.
    ///     Refuses with <see cref="Refusal.InvalidFilter" />, a filter of tasks among what it refuses.
    /// </summary>
    Task<Expression<Func<Project, bool>>?> CompileAsync(FilterRequest request, CancellationToken cancellationToken);
}
