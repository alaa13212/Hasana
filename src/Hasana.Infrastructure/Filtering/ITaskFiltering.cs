using System.Linq.Expressions;
using Hasana.Application.Refusals;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Filtering;

/// <summary>Turns a filter into the test the database runs on tasks.</summary>
internal interface ITaskFiltering
{
    /// <summary>
    ///     The tasks that pass the filter of <paramref name="request" />, to be applied on top of what the reader may read; null when
    ///     it asks nothing. Refuses with <see cref="Refusal.InvalidFilter" />.
    /// </summary>
    Task<Expression<Func<TaskItem, bool>>?> CompileAsync(FilterRequest request, CancellationToken cancellationToken);
}
