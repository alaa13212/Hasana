using Hasana.Application.Refusals;
using Hasana.Domain.People;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.SignIn;

internal sealed class PasswordSignIns(
    HasanaDbContext db,
    IProviderConnections connections,
    IProviderClient client,
    ILogger<PasswordSignIns> logger) : IPasswordSignIns
{
    /// <summary>Whether the provider signs people in, or null until it is asked.</summary>
    private bool? _isProviderWorking;

    public async Task<bool> AreOpenToAsync(long personId, int sessionVersion, CancellationToken cancellationToken)
    {
        if (await db.ReadTeamSourceAsync(cancellationToken) != TeamSource.ProviderGroups)
            return true;
        if (!await IsCurrentAdminAsync(personId, sessionVersion, cancellationToken))
            return false;

        _isProviderWorking ??= await IsProviderWorkingAsync(cancellationToken);
        if (_isProviderWorking.Value || await db.IsPasswordSignInOffAsync(cancellationToken) || !await IsCurrentAdminAsync(personId, sessionVersion, cancellationToken))
            return false;

        logger.LogWarning("Workspace admin PersonId={PersonId} may sign in with a password, the sign-in provider fails", personId);
        return true;
    }

    private Task<bool> IsCurrentAdminAsync(long personId, int sessionVersion, CancellationToken cancellationToken) =>
        db.People.Where(Person.IS_ACTIVE_WORKSPACE_ADMIN).AnyAsync(person => person.Id == personId && person.SessionVersion == sessionVersion, cancellationToken);

    /// <summary>Whether nothing shows that the provider fails, in its configuration, Hasana's client secret or its answers to Hasana's client.</summary>
    private async Task<bool> IsProviderWorkingAsync(CancellationToken cancellationToken)
    {
        try
        {
            OpenedProvider provider = await connections.OpenAsync(cancellationToken);
            return await client.TakesClientAsync(provider, cancellationToken);
        }
        catch (RefusedException refused)
        {
            return refused is not ProviderFailingException;
        }
    }
}
