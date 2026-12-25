using Hasana.Application.SignIn;
using Hasana.Domain.People;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Teams;

internal sealed class TeamPolicyLog(HasanaDbContext db, ICurrentSession session, TimeProvider clock) : ITeamPolicyLog
{
    public async Task RecordAsync(PolicyEdit edit, CancellationToken cancellationToken)
    {
        long callerId = session.RequirePersonId();
        Person caller = await db.People.AsNoTracking().SingleAsync(person => person.Id == callerId, cancellationToken);
        TeamPolicyChange change = new() { TeamId = edit.TeamId, Policy = edit.Policy, From = edit.From, To = edit.To };
        change.RecordAuthor(caller, clock.GetUtcNow());
        db.TeamPolicyChanges.Add(change);
    }
}
