using Hasana.Application.Refusals;
using Hasana.Domain.People;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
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

    public async Task<bool> AreOpenToAsync(long personId, CancellationToken cancellationToken)
    {
        if (await db.ReadTeamSourceAsync(cancellationToken) != TeamSource.ProviderGroups)
            return true;
        if (!await IsAdminAsync(personId, cancellationToken))
            return false;

        _isProviderWorking ??= await IsProviderWorkingAsync(cancellationToken);
        if (_isProviderWorking.Value || !await IsAdminAsync(personId, cancellationToken))
            return false;

        logger.LogWarning("Workspace admin PersonId={PersonId} may sign in with a password, the sign-in provider fails", personId);
        return true;
    }

    private Task<bool> IsAdminAsync(long personId, CancellationToken cancellationToken) =>
        db.People.Where(Person.IS_ACTIVE_WORKSPACE_ADMIN).AnyAsync(person => person.Id == personId, cancellationToken);

    /// <summary>Whether the provider gives its configuration and takes Hasana's client id and secret.</summary>
    private async Task<bool> IsProviderWorkingAsync(CancellationToken cancellationToken)
    {
        try
        {
            OpenedProvider provider = await connections.OpenAsync(cancellationToken);
            return await client.TakesClientAsync(provider, cancellationToken);
        }
        catch (RefusedException)
        {
            return false;
        }
    }
}
