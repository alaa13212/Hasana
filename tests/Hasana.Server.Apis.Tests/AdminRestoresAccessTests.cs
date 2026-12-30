using System.Net;
using Hasana.Application.AuthenticatorCodes;
using Hasana.Application.PasswordResets;
using Hasana.Application.Refusals;
using Hasana.Application.Settings;
using Hasana.Application.SignIn;
using Hasana.Domain.Organisations;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>Huda, a workspace admin of an install that sends no email, lets Omar back in.</summary>
public sealed class AdminRestoresAccessTests(PostgresContainer postgres) : OmarAccessTestsBase(postgres)
{
    [Fact]
    public async Task A_copied_link_sets_a_new_password_once_and_the_change_list_names_it_without_its_secret()
    {
        CopiedPasswordResetLink link = await CopyAsync(Huda, Omar.Id);

        await ResetAsync(link.Token);

        await Server.Api<ISignInService>(new CookieContainer()).SignInAsync(new PasswordSignIn { Email = Omar.Email, Password = NEW_PASSWORD }, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidPasswordResetLink, () => ResetAsync(link.Token));
        SettingChange change = Assert.Single(await ChangesAsync());
        Assert.Equal((OrganisationSetting.PasswordResetLink, "Huda Al-Harbi", Server.Clock.GetUtcNow()), (change.Setting, change.ChangedBy, change.ChangedAt));
        Assert.Equal(["Omar Salem", "NoResetLink"], change.From);
        Assert.Equal(["Omar Salem", "ResetLinkCopied"], change.To);
        Assert.DoesNotContain(change.From.Concat(change.To), value => value.Contains(link.Token, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_copied_link_ends_after_an_hour_and_when_another_takes_its_place()
    {
        CopiedPasswordResetLink first = await CopyAsync(Huda, Omar.Id);
        CopiedPasswordResetLink second = await CopyAsync(Huda, Omar.Id);

        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidPasswordResetLink, () => ResetAsync(first.Token));
        Server.Clock.Advance(PasswordResetLink.LIFETIME);
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidPasswordResetLink, () => ResetAsync(second.Token));
    }

    [Fact]
    public async Task The_change_list_says_a_link_was_copied_before_only_while_that_one_worked()
    {
        TestWorkspace.Member noor = await Workspace.AddAdminAsync("Noor Saleh");
        await CopyAsync(Huda, Omar.Id);
        await CopyAsync(Huda, Omar.Id);
        Server.Clock.Advance(PasswordResetLink.LIFETIME);
        await CopyAsync(noor, Omar.Id);
        await PeopleAs(Huda).RemoveWorkspaceAdminAsync(noor.Id, Ct);
        await CopyAsync(Huda, Omar.Id);

        IEnumerable<SettingChange> copied = (await ChangesAsync()).Where(change => change.Setting == OrganisationSetting.PasswordResetLink);
        Assert.Equal(["NoResetLink", "NoResetLink", "ResetLinkCopied", "NoResetLink"], copied.Select(change => change.From[1]));
    }

    [Fact]
    public async Task A_copied_link_ends_with_the_role_of_the_admin_who_copied_it()
    {
        TestWorkspace.Member noor = await Workspace.AddAdminAsync("Noor Saleh");
        CopiedPasswordResetLink link = await CopyAsync(noor, Omar.Id);
        await OpenAsync(link.Token);

        await PeopleAs(Huda).RemoveWorkspaceAdminAsync(noor.Id, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidPasswordResetLink, () => OpenAsync(link.Token));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidPasswordResetLink, () => ResetAsync(link.Token));
    }

    [Fact]
    public async Task The_link_of_a_deactivated_person_says_so_on_opening()
    {
        CopiedPasswordResetLink link = await CopyAsync(Huda, Omar.Id);
        await using (HasanaDbContext db = Workspace.OpenDatabase())
            await db.People.Where(person => person.Id == Omar.Id).ExecuteUpdateAsync(update => update.SetProperty(person => person.DeactivatedAt, Server.Clock.GetUtcNow()), Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.PersonDeactivated, () => OpenAsync(link.Token));
    }

    [Fact]
    public async Task A_copied_link_works_for_someone_whose_email_at_the_provider_differs()
    {
        await using (HasanaDbContext db = Workspace.OpenDatabase())
            await db.People.Where(person => person.Id == Omar.Id).ExecuteUpdateAsync(update => update.SetProperty(person => person.ProviderEmail, "omar.new@alnoor.example"), Ct);

        CopiedPasswordResetLink link = await CopyAsync(Huda, Omar.Id);
        await OpenAsync(link.Token);
        await ResetAsync(link.Token);

        await Server.Api<ISignInService>(new CookieContainer()).SignInAsync(new PasswordSignIn { Email = Omar.Email, Password = NEW_PASSWORD }, Ct);
    }

    [Fact]
    public async Task No_link_is_copied_by_a_member_or_for_someone_it_would_not_let_in()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => CopyAsync(Omar, Huda.Id));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPerson, () => CopyAsync(Huda, TestWorkspace.UNKNOWN_ID));
        await SetSourceAsync(TeamSource.ProviderGroups);
        await TestWorkspace.AssertRefusedAsync(Refusal.ProviderSignInNeeded, () => CopyAsync(Huda, Omar.Id));
        await SetSourceAsync(TeamSource.Hasana);
        await PeopleAs(Huda).DeactivateAsync(Omar.Id, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.PersonDeactivated, () => CopyAsync(Huda, Omar.Id));
        await using (HasanaDbContext db = Workspace.OpenDatabase())
            await db.People.Where(person => person.Id == Omar.Id).ExecuteUpdateAsync(update => update.SetProperty(person => person.DeactivatedAt, (DateTimeOffset?)null).SetProperty(person => person.PasswordHash, (string?)null), Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.NoPasswordAccount, () => CopyAsync(Huda, Omar.Id));
    }

    [Fact]
    public async Task No_link_is_copied_while_password_sign_in_is_off()
    {
        await SignInProviderTests.ConnectAsync(Server, Huda.Browser);
        await SignInProviderTests.TurnPasswordSignInOffAsync(Server, Huda.Browser);

        await TestWorkspace.AssertRefusedAsync(Refusal.PasswordSignInOff, () => CopyAsync(Huda, Omar.Id));
    }

    [Fact]
    public async Task An_admin_removes_a_lost_authenticator_code_which_ends_the_persons_sessions_and_is_listed()
    {
        await AddCodeAsync(Omar.Browser);
        Assert.True((await PeopleAs(Huda).ListAsync(Ct)).Single(person => person.Id == Omar.Id).HasAuthenticatorCode);

        await PeopleAs(Huda).RemoveAuthenticatorCodeAsync(Omar.Id, Ct);

        await Server.Api<ISignInService>(new CookieContainer()).SignInAsync(new PasswordSignIn { Email = Omar.Email, Password = SetupTests.PASSWORD }, Ct);
        Server.Clock.Advance(SessionRecheck.INTERVAL);
        Assert.Null((await Server.Api<ISignInService>(Omar.Browser).GetStateAsync(Ct)).Person);
        SettingChange change = Assert.Single(await ChangesAsync());
        Assert.Equal((OrganisationSetting.AuthenticatorCode, "Huda Al-Harbi"), (change.Setting, change.ChangedBy));
        Assert.Equal(["Omar Salem", "AuthenticatorCodeRemoved"], change.To);
        await TestWorkspace.AssertRefusedAsync(Refusal.AuthenticatorCodeNotSet, () => PeopleAs(Huda).RemoveAuthenticatorCodeAsync(Omar.Id, Ct));
    }

    [Fact]
    public async Task Nobody_removes_their_own_code_from_the_list_of_people_and_a_member_removes_nobodys()
    {
        await AddCodeAsync(Huda.Browser);

        await TestWorkspace.AssertRefusedAsync(Refusal.CannotRemoveOwnAuthenticatorCode, () => PeopleAs(Huda).RemoveAuthenticatorCodeAsync(Huda.Id, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => PeopleAs(Omar).RemoveAuthenticatorCodeAsync(Huda.Id, Ct));
    }

    [Fact]
    public async Task Only_an_admin_signed_in_with_an_admin_link_removes_their_own_code_without_it()
    {
        await AddCodeAsync(Huda.Browser);
        Assert.True((await CodesIn(Huda.Browser).GetStatusAsync(Ct)).IsCodeAsked);
        await TestWorkspace.AssertRefusedAsync(Refusal.WrongAuthenticatorCode, () => CodesIn(Huda.Browser).RemoveAsync(new RemoveAuthenticatorCodeForm(), Ct));
        CookieContainer browser = new();
        await AdminSignInLinkTests.SignInAsync(Server, browser);
        Assert.False((await CodesIn(browser).GetStatusAsync(Ct)).IsCodeAsked);

        await CodesIn(browser).RemoveAsync(new RemoveAuthenticatorCodeForm(), Ct);

        Assert.False((await CodesIn(browser).GetStatusAsync(Ct)).HasCode);
        Assert.Equal(["Huda Al-Harbi", "AuthenticatorCodeRemoved"], Assert.Single(await ChangesAsync()).To);
    }

    private Task<PasswordResetDetails> OpenAsync(string token) => Server.Api<IPasswordResetService>(new CookieContainer()).OpenAsync(token, Ct);

    private async Task SetSourceAsync(TeamSource source)
    {
        await using HasanaDbContext db = Workspace.OpenDatabase();
        await db.Organisations.ExecuteUpdateAsync(update => update.SetProperty(organisation => organisation.TeamSource, source), Ct);
    }
}
