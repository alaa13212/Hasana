using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.People;
using Hasana.Domain.SignIn;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Hasana.Infrastructure.SignIn;

internal sealed class SignInProviderService(HasanaDbContext db, IProviderConnections connections, ICurrentPerson currentPerson) : ISignInProviderService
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
        await RequireAdminWhoCanSignInAsync(provider, cancellationToken);
        await currentPerson.SaveAsWorkspaceAdminAsync(Refusal.WorkspaceAdminsOnly, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        await db.Entry(admin).ReloadAsync(cancellationToken);
        return SettingsFor(admin, provider);
    }

    public async Task<SignInProviderSettings> SwitchPasswordSignInAsync(PasswordSignInSwitch change, CancellationToken cancellationToken)
    {
        Person admin = await WorkspaceAdminAsync(cancellationToken);
        await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.HoldSignInProviderAsync(cancellationToken);
        SignInProvider? provider = await connections.FindAsync(cancellationToken);
        if (provider is null)
            return change.IsOn ? SettingsFor(admin, provider) : throw new RefusedException(Refusal.NoSignInProvider);
        if (!change.IsOn && admin.ProviderSubject is null)
            throw new RefusedException(Refusal.ProviderSignInNotTried);

        provider.IsPasswordSignInOff = !change.IsOn;
        if (!change.IsOn)
            await RequireAdminWhoCanSignInAsync(provider, cancellationToken);
        await currentPerson.SaveAsWorkspaceAdminAsync(Refusal.WorkspaceAdminsOnly, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return SettingsFor(admin, provider);
    }

    private static SignInProviderSettings SettingsFor(Person admin, SignInProvider? provider) =>
        new(provider is null ? null : ConnectedProvider.From(provider), SignInProvider.IsPasswordSignInOn(provider), provider is not null && admin.ProviderSubject is not null);

    /// <summary>
    ///     Refuses with <see cref="Refusal.NoAdminCouldSignIn" /> when <paramref name="provider" />, as it is about to be saved, lets no
    ///     active workspace admin sign in, with a password or through it.
    /// </summary>
    private async Task RequireAdminWhoCanSignInAsync(SignInProvider provider, CancellationToken cancellationToken)
    {
        List<Person> admins = await db.People.AsNoTracking().Where(Person.IS_ACTIVE_WORKSPACE_ADMIN).ToListAsync(cancellationToken);
        if (!admins.Any(admin => (admin.HasPasswordAccount && SignInProvider.IsPasswordSignInOn(provider)) || provider.Allows(admin)))
            throw new RefusedException(Refusal.NoAdminCouldSignIn);
    }

    /// <summary>The person asking, refused with <see cref="Refusal.WorkspaceAdminsOnly" /> unless they are an active workspace admin.</summary>
    private Task<Person> WorkspaceAdminAsync(CancellationToken cancellationToken) =>
        currentPerson.GetWorkspaceAdminAsync(Refusal.WorkspaceAdminsOnly, cancellationToken);
}
