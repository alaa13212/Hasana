using Hasana.Application.Push;
using Hasana.Application.SignIn;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.SignIn;

internal sealed class PersonAccess(HasanaDbContext db, ICurrentSession session, IPushHere push, TimeProvider clock) : IPersonAccess
{
    public async Task<SessionSignIn?> FindHereAsync(long personId, CancellationToken cancellationToken)
    {
        if (session.PersonId != personId)
            return null;

        SessionSignIn signIn = await session.GetSignInAsync();
        return await db.People.AnyAsync(person => person.Id == personId && person.SessionVersion == signIn.Version, cancellationToken) ? signIn : null;
    }

    public async Task<SessionSignIn?> EndElsewhereAsync(long personId, CancellationToken cancellationToken)
    {
        await EndAgentsAsync(personId, cancellationToken);
        await db.HoldPersonAsync(personId, cancellationToken);
        await push.EndElsewhereAsync(personId, cancellationToken);
        SessionSignIn? here = await FindHereAsync(personId, cancellationToken);
        await db.People.Where(person => person.Id == personId)
            .ExecuteUpdateAsync(update => update.SetProperty(person => person.SessionVersion, person => person.SessionVersion + 1), cancellationToken);
        return here is { } signIn ? signIn with { Version = signIn.Version + 1 } : null;
    }

    /// <summary>Ends the agent connections of the person with <paramref name="personId" />, and their codes no agent has used, while no connection is being made.</summary>
    private async Task EndAgentsAsync(long personId, CancellationToken cancellationToken)
    {
        await db.HoldConnectingAsync(cancellationToken);
        await db.AgentConnections.Where(connection => connection.PersonId == personId).EndAsync(clock.GetUtcNow(), cancellationToken);
        await db.AgentAuthorizationCodes.Where(code => code.PersonId == personId && code.ConnectionId == null).ExecuteDeleteAsync(cancellationToken);
    }
}
