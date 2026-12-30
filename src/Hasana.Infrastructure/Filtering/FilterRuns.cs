using Hasana.Application.Calendar;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Views;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Filtering;

internal sealed class FilterRuns(HasanaDbContext db, IWorkingCalendarService calendars, IStaleConditions stale, TimeProvider clock) : IFilterRuns
{
    public async Task<FilterRun> StartAsync(FilterRequest request, CancellationToken cancellationToken)
    {
        if (!request.IsMarked)
            await stale.MarkAsync(request.Filter, new ThingBounds(request.Scope, request.ProjectId) { IsTaskAnywhere = true }, cancellationToken);

        long personId = request.Scope.PersonId;
        List<long> myTeamIds = await db.TeamMemberships.Where(membership => membership.PersonId == personId).Select(membership => membership.TeamId).ToListAsync(cancellationToken);
        return new FilterRun(request.Scope, request.ProjectId, request.Calendar ?? await calendars.ReadCalendarAsync(clock, cancellationToken), myTeamIds) { AlsoReadBy = request.AlsoReadBy };
    }
}
