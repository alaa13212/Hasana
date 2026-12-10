using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.People;
using Hasana.Domain.SignIn;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Hasana.Infrastructure.SignIn;

internal sealed class SignInProviderService(HasanaDbContext db, IProviderConnections connections, ICurrentSession session) : ISignInProviderService
{
    public async Task<SignInProviderSettings> GetSettingsAsync(CancellationToken cancellationToken)
    {
        Person admin = await WorkspaceAdminAsync(cancellationToken);
        return SettingsFor(admin, await connections.FindAsync(cancellationToken));
    }

    public async Task<SignInProviderSettings> ConnectAsync(SignInProviderForm form, CancellationToken cancellationToken)
    {
        Person admin = await WorkspaceAdminAsync(cancellationToken);
        await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        SignInProvider provider = await connections.ConnectAsync(form, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        await db.Entry(admin).ReloadAsync(cancellationToken);
        return SettingsFor(admin, provider);
    }

    public async Task<SignInProviderSettings> SwitchPasswordSignInAsync(PasswordSignInSwitch change, CancellationToken cancellationToken)
    {
        Person admin = await WorkspaceAdminAsync(cancellationToken);
        SignInProvider? provider = await connections.FindAsync(cancellationToken);
        if (provider is null)
            return change.IsOn ? SettingsFor(admin, provider) : throw new RefusedException(Refusal.NoSignInProvider);
        if (!change.IsOn && admin.ProviderSubject is null)
            throw new RefusedException(Refusal.ProviderSignInNotTried);

        provider.IsPasswordSignInOff = !change.IsOn;
        await db.SaveChangesAsync(cancellationToken);
        return SettingsFor(admin, provider);
    }

    private static SignInProviderSettings SettingsFor(Person admin, SignInProvider? provider) =>
        new(provider is null ? null : ConnectedProvider.From(provider), SignInProvider.IsPasswordSignInOn(provider), provider is not null && admin.ProviderSubject is not null);

    /// <summary>The person asking, refused with <see cref="Refusal.WorkspaceAdminsOnly" /> unless they are a workspace admin.</summary>
    private async Task<Person> WorkspaceAdminAsync(CancellationToken cancellationToken)
    {
        long? id = session.PersonId;
        Person? person = id is null ? null : await db.People.SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);
        return person is { IsWorkspaceAdmin: true } ? person : throw new RefusedException(Refusal.WorkspaceAdminsOnly);
    }
}
