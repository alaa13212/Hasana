using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.Organisations;
using Hasana.Domain.People;
using Hasana.Domain.SignIn;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Organisations;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage;

namespace Hasana.Infrastructure.SignIn;

internal sealed class SignInProviderService(HasanaDbContext db, IProviderConnections connections, IStartConfiguration startConfiguration, ICurrentPerson currentPerson, IChangeList changes) : ISignInProviderService
{
    public async Task<SignInProviderSettings> GetSettingsAsync(CancellationToken cancellationToken)
    {
        Person admin = await WorkspaceAdminAsync(cancellationToken);
        return await SettingsForAsync(admin, await connections.FindAsync(cancellationToken), cancellationToken);
    }

    public async Task<SignInProviderSettings> ConnectAsync(SignInProviderForm form, CancellationToken cancellationToken)
    {
        Person admin = await WorkspaceAdminAsync(cancellationToken);
        await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        SignInProvider provider = await connections.ConnectAsync(form, cancellationToken);
        EntityEntry<SignInProvider> entry = db.Entry(provider);
        SignInProvider? before = entry.State == EntityState.Added ? null : (SignInProvider)entry.OriginalValues.ToObject();
        if (OrganisationSettingChange.OfProvider(before, provider) is { } change)
            changes.Add(admin, change);

        await RequireAdminWhoCanSignInAsync(provider, cancellationToken);
        await currentPerson.SaveAsWorkspaceAdminAsync(Refusal.WorkspaceAdminsOnly, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        startConfiguration.Forget();
        await db.Entry(admin).ReloadAsync(cancellationToken);
        return await SettingsForAsync(admin, provider, cancellationToken);
    }

    public async Task<SignInProviderSettings> SwitchPasswordSignInAsync(PasswordSignInSwitch change, CancellationToken cancellationToken)
    {
        Person admin = await WorkspaceAdminAsync(cancellationToken);
        await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.HoldSignInProviderAsync(cancellationToken);
        SignInProvider? provider = await connections.FindAsync(cancellationToken);
        if (provider is null)
            return change.IsOn ? await SettingsForAsync(admin, provider, cancellationToken) : throw new RefusedException(Refusal.NoSignInProvider);
        if (!change.IsOn && admin.ProviderSubject is null)
            throw new RefusedException(Refusal.ProviderSignInNotTried);

        if (provider.IsPasswordSignInOff == change.IsOn)
            changes.Add(admin, OrganisationSettingChange.OfPasswordSignIn(change.IsOn));

        provider.IsPasswordSignInOff = !change.IsOn;
        if (!change.IsOn)
            await RequireAdminWhoCanSignInAsync(provider, cancellationToken);
        await currentPerson.SaveAsWorkspaceAdminAsync(Refusal.WorkspaceAdminsOnly, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await SettingsForAsync(admin, provider, cancellationToken);
    }

    public async Task<SignInProviderSettings> DisconnectAsync(CancellationToken cancellationToken)
    {
        Person admin = await WorkspaceAdminAsync(cancellationToken);
        await db.ChangeTogetherAsync(async () =>
        {
            await db.HoldTeamSourceAsync(cancellationToken);
            await db.HoldSignInProviderAsync(cancellationToken);
            await db.HoldWorkspaceAdminsAsync(cancellationToken);
            if (await connections.FindAsync(cancellationToken) is not { } provider)
                return;
            if ((await SettingsForAsync(admin, provider, cancellationToken)).DisconnectRefusals is [Refusal missing, ..])
                throw new RefusedException(missing);

            changes.Add(admin, OrganisationSettingChange.OfProvider(provider, null)!);
            (await db.Organisations.SingleAsync(cancellationToken)).DisconnectedIssuer = provider.Issuer;
            db.SignInProviders.Remove(provider);
            await db.LastProviderGroups.ExecuteDeleteAsync(cancellationToken);
            await currentPerson.SaveAsWorkspaceAdminAsync(Refusal.WorkspaceAdminsOnly, cancellationToken);
        });
        startConfiguration.Forget();
        return await SettingsForAsync(admin, null, cancellationToken);
    }

    private async Task<SignInProviderSettings> SettingsForAsync(Person admin, SignInProvider? provider, CancellationToken cancellationToken) =>
        SignInProviderSettings.From(provider, new SignInSettingsReadout(
            admin,
            provider is not null && await HasRefreshTokensAsync(provider, cancellationToken),
            await db.ReadTeamSourceAsync(cancellationToken),
            await CountAsync(cancellationToken)));

    private async Task<SignInCounts> CountAsync(CancellationToken cancellationToken)
    {
        IQueryable<Person> active = db.People.Where(person => person.DeactivatedAt == null);
        return new SignInCounts(
            await active.CountAsync(person => person.PasswordHash != null && person.ProviderSubject == null, cancellationToken),
            await active.CountAsync(person => person.PasswordHash == null && person.ProviderSubject != null, cancellationToken),
            await db.People.Where(Person.IS_ACTIVE_WORKSPACE_ADMIN).AnyAsync(person => person.PasswordHash != null, cancellationToken));
    }

    /// <summary>
    ///     Whether the last sign-in of every active person who signed in through <paramref name="provider" /> brought a refresh token, or,
    ///     while there is none, whether its configuration offers them.
    /// </summary>
    private async Task<bool> HasRefreshTokensAsync(SignInProvider provider, CancellationToken cancellationToken)
    {
        List<bool> outcomes = await db.People.Where(person => person.DeactivatedAt == null && person.DidProviderGiveRefreshToken != null)
            .Select(person => person.DidProviderGiveRefreshToken!.Value).Distinct().ToListAsync(cancellationToken);
        return outcomes.Count == 0 ? provider.HasListedRefreshTokens : !outcomes.Contains(false);
    }

    /// <summary>
    ///     Refuses with <see cref="Refusal.NoAdminCouldSignIn" /> when <paramref name="provider" />, as it is about to be saved, lets no
    ///     active workspace admin sign in through it, nor with a password while the provider's groups are not the Team source.
    /// </summary>
    private async Task RequireAdminWhoCanSignInAsync(SignInProvider provider, CancellationToken cancellationToken)
    {
        bool isPasswordOpen = SignInProvider.IsPasswordSignInOn(provider) && await db.ReadTeamSourceAsync(cancellationToken) != TeamSource.ProviderGroups;
        List<Person> admins = await db.People.AsNoTracking().Where(Person.IS_ACTIVE_WORKSPACE_ADMIN).ToListAsync(cancellationToken);
        if (!admins.Any(admin => (admin.HasPasswordAccount && isPasswordOpen) || provider.Allows(admin)))
            throw new RefusedException(Refusal.NoAdminCouldSignIn);
    }

    /// <summary>The person asking, refused with <see cref="Refusal.WorkspaceAdminsOnly" /> unless they are an active workspace admin.</summary>
    private Task<Person> WorkspaceAdminAsync(CancellationToken cancellationToken) =>
        currentPerson.GetWorkspaceAdminAsync(Refusal.WorkspaceAdminsOnly, cancellationToken);
}
