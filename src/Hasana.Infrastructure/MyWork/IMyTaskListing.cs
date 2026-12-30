using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.MyWork;

/// <summary>Finds what is on people's My Tasks.</summary>
internal interface IMyTaskListing
{
    /// <summary>A query of the tasks on the My Tasks of the person with <paramref name="personId" />: those assigned to them, open or completed lately, and the open ones they owe an answer on or, stalled, must ask somebody else for.</summary>
    Task<IQueryable<TaskItem>> QueryAsync(long personId, CancellationToken cancellationToken);
}
