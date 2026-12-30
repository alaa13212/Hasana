using System.Net;
using Hasana.Application.Invites;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Settings;
using Hasana.Application.SignIn;
using Hasana.Application.TeamSources;
using Hasana.Domain.Organisations;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>When a workspace admin may disconnect the sign-in provider, what that ends and what comes back with it.</summary>
public sealed class DisconnectedProviderTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly ProviderAccount HUDA = new("huda-at-provider", "huda@alnoor.example", Name: "Huda Al-Harbi", Groups: ["administrators"]);
    private static readonly ProviderAccount SARA = new("sara-at-provider", "sara@alnoor.example", Name: "Sara Al-Qahtani", Groups: []);

    private static readonly TimeSpan SECOND = TimeSpan.FromSeconds(1);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;

    private HasanaSession Server => _workspace.Server;

    private CookieContainer Admin => _workspace.Admin.Browser;

    private ISignInProviderService Settings => Server.Api<ISignInProviderService>(Admin);

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAloneAsync(postgres);
        await SignInProviderTests.ConnectAsync(Server, Admin);
        await OwnOrganisationAsync();
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Disconnecting_ends_its_sessions_at_their_next_re_check_and_leaves_those_from_a_password(bool hasRefreshTokens)
    {
        Server.Provider.HasRefreshTokens = hasRefreshTokens;
        CookieContainer sara = new();
        await Server.SignInThroughProviderAsync(sara, SARA);

        SignInProviderSettings settings = await Settings.DisconnectAsync(Ct);

        Assert.Null(settings.Provider);
        Assert.True(settings.IsPasswordSignInOn);
        Assert.False((await StateAsync(new CookieContainer())).IsProviderConnected);
        await TestWorkspace.AssertRefusedAsync(Refusal.NoSignInProvider, () => HasanaServer.StartProviderSignInAsync(Server.Api<ISignInService>(new CookieContainer())));
        Server.Clock.Advance(SessionRecheck.INTERVAL - SECOND);
        Assert.NotNull((await StateAsync(sara)).Person);
        Server.Clock.Advance(SECOND);
        Assert.Null((await StateAsync(sara)).Person);
        Assert.NotNull((await StateAsync(Admin)).Person);
    }

    [Fact]
    public async Task The_settings_count_who_has_only_a_password_and_who_only_the_provider()
    {
        await _workspace.AddPersonAsync("Noor Saleh");
        TestWorkspace.Member left = await _workspace.AddPersonAsync("Omar Haddad");
        await Server.SignInThroughProviderAsync(new CookieContainer(), SARA);
        await Server.SignInThroughProviderAsync(new CookieContainer(), HUDA);
        await using HasanaDbContext db = Server.OpenDatabase();
        await db.People.Where(person => person.Id == left.Id).ExecuteUpdateAsync(update => update.SetProperty(person => person.DeactivatedAt, Server.Clock.GetUtcNow()), Ct);
        int passwords = await db.People.CountAsync(person => person.DeactivatedAt == null && person.PasswordHash != null && person.ProviderSubject == null, Ct);

        SignInProviderSettings settings = await Settings.GetSettingsAsync(Ct);

        Assert.Equal((passwords, 1), (settings.PasswordOnlyCount, settings.ProviderOnlyCount));
    }

    [Fact]
    public async Task Someone_who_only_signed_in_through_it_keeps_their_account_and_sets_a_password_with_an_invite()
    {
        long sara = (await Server.SignInThroughProviderAsync(new CookieContainer(), SARA))!.Id;
        await Settings.DisconnectAsync(Ct);
        IInviteService invites = Server.Api<IInviteService>(Admin);

        SentInvite invite = await invites.InviteAsync(new InviteForm { Name = "Sara", Email = SARA.Email, ConfirmedPersonId = sara }, Ct);
        CookieContainer browser = new();
        await Server.Api<IInviteService>(browser).AcceptAsync(new AcceptInviteForm { Token = invite.Token, Password = SetupTests.PASSWORD }, Ct);

        Assert.Equal((sara, "Sara Al-Qahtani"), ((await StateAsync(browser)).Person?.Id, (await StateAsync(browser)).Person?.Name));
    }

    [Fact]
    public async Task The_same_provider_connected_again_gives_people_their_accounts_back_by_their_account_there()
    {
        long sara = (await Server.SignInThroughProviderAsync(new CookieContainer(), SARA))!.Id;
        await Settings.DisconnectAsync(Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingClientSecret, () => Settings.ConnectAsync(SignInProviderTests.Form(form => form.ClientSecret = string.Empty), Ct));

        await SignInProviderTests.ConnectAsync(Server, Admin);

        Assert.Equal(sara, (await Server.SignInThroughProviderAsync(new CookieContainer(), SARA with { Email = "sara.q@alnoor.example" }))?.Id);
    }

    [Fact]
    public async Task Another_provider_connected_afterwards_never_gives_an_account_by_the_id_the_first_one_used()
    {
        long sara = (await Server.SignInThroughProviderAsync(new CookieContainer(), SARA))!.Id;
        await Settings.DisconnectAsync(Ct);

        await ProviderRefreshTokenTests.ReplaceWithGoogleAsync(Server, Admin);

        SignedInPerson? stranger = await Server.SignInThroughProviderAsync(new CookieContainer(), SARA with { Email = "stranger@alnoor.example", Name = "A stranger" });
        Assert.NotEqual(sara, stranger?.Id);
        Assert.Equal("A stranger", stranger?.Name);
    }

    [Fact]
    public async Task Another_provider_connected_afterwards_gives_people_their_accounts_back_by_their_verified_email()
    {
        long sara = (await Server.SignInThroughProviderAsync(new CookieContainer(), SARA))!.Id;
        await Settings.DisconnectAsync(Ct);

        await ProviderRefreshTokenTests.ReplaceWithGoogleAsync(Server, Admin);

        Assert.Equal(sara, (await Server.SignInThroughProviderAsync(new CookieContainer(), SARA with { Subject = "sara-at-google" }))?.Id);
    }

    [Fact]
    public async Task While_password_sign_in_is_off_it_stays_connected()
    {
        await SignInProviderTests.TurnPasswordSignInOffAsync(Server, Admin);

        await AssertKeptAsync(Refusal.DisconnectNeedsPasswordSignIn);
    }

    [Fact]
    public async Task While_teams_come_from_its_groups_it_stays_connected()
    {
        await SwitchToGroupsAsync();

        await AssertKeptAsync(Refusal.DisconnectNeedsHasanaTeams);
    }

    [Fact]
    public async Task While_no_active_admin_has_a_password_it_stays_connected()
    {
        await using HasanaDbContext db = Server.OpenDatabase();
        await db.People.ExecuteUpdateAsync(update => update.SetProperty(person => person.PasswordHash, (string?)null), Ct);

        await AssertKeptAsync(Refusal.DisconnectNeedsAdminPassword);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Disconnected_while_teams_are_switched_to_its_groups_one_of_the_two_is_refused(bool isSwitchFirst)
    {
        await MapAdminsAsync();
        await Server.SignInThroughProviderAsync(Admin, HUDA);
        Func<Task> turn = SwitchAsync;
        Func<Task> disconnect = () => Settings.DisconnectAsync(Ct);

        (Refusal? first, Refusal? second) = await Server.InTurnAsync($"SELECT 1 FROM organisations FOR UPDATE", isSwitchFirst ? (turn, disconnect) : (disconnect, turn));

        Assert.Equal((null, isSwitchFirst ? Refusal.DisconnectNeedsHasanaTeams : Refusal.NoSignInProvider), (first, second));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Disconnected_while_password_sign_in_is_turned_off_one_of_the_two_is_refused(bool isSwitchFirst)
    {
        await Server.SignInThroughProviderAsync(Admin, HUDA);
        Func<Task> turnOff = () => Settings.SwitchPasswordSignInAsync(new PasswordSignInSwitch { IsOn = false }, Ct);
        Func<Task> disconnect = () => Settings.DisconnectAsync(Ct);

        (Refusal? first, Refusal? second) = await Server.InTurnAsync($"SELECT 1 FROM sign_in_providers FOR UPDATE", isSwitchFirst ? (turnOff, disconnect) : (disconnect, turnOff));

        Assert.Equal((null, isSwitchFirst ? Refusal.DisconnectNeedsPasswordSignIn : Refusal.NoSignInProvider), (first, second));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task While_it_is_disconnected_the_last_active_admin_with_a_password_stays_one(bool isDeactivated)
    {
        TestWorkspace.Member noor = await AddAdminWithoutPasswordAsync();
        await Settings.DisconnectAsync(Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.LastAdminWithPassword, () => LoseHudaAsync(noor, isDeactivated));

        await _workspace.AddAdminAsync("Omar Haddad");
        await LoseHudaAsync(noor, isDeactivated);
        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => Server.Api<IPersonService>(Admin).ListAsync(Ct));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task While_it_is_connected_an_admin_with_a_password_need_not_stay(bool isDeactivated)
    {
        TestWorkspace.Member noor = await AddAdminWithoutPasswordAsync();

        await LoseHudaAsync(noor, isDeactivated);

        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => Server.Api<IPersonService>(Admin).ListAsync(Ct));
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task Disconnected_while_the_last_admin_with_a_password_goes_one_of_the_two_is_refused(bool isDeactivated, bool isDisconnectFirst)
    {
        TestWorkspace.Member noor = await AddAdminWithoutPasswordAsync();
        Func<Task> disconnect = () => Server.Api<ISignInProviderService>(noor.Browser).DisconnectAsync(Ct);
        Func<Task> lose = () => LoseHudaAsync(noor, isDeactivated);

        (Refusal? first, Refusal? second) = await Server.InTurnAsync($"SELECT 1 FROM people WHERE is_workspace_admin FOR UPDATE", isDisconnectFirst ? (disconnect, lose) : (lose, disconnect));

        Assert.Equal((null, isDisconnectFirst ? Refusal.LastAdminWithPassword : Refusal.DisconnectNeedsAdminPassword), (first, second));
    }

    [Fact]
    public async Task Of_two_admins_with_a_password_deactivated_at_once_while_it_is_disconnected_one_stays()
    {
        TestWorkspace.Member noor = await AddAdminWithoutPasswordAsync();
        TestWorkspace.Member omar = await _workspace.AddAdminAsync("Omar Haddad");
        await Settings.DisconnectAsync(Ct);
        IPersonService people = Server.Api<IPersonService>(noor.Browser);

        (Refusal? first, Refusal? second) = await Server.InTurnAsync($"SELECT 1 FROM people WHERE is_workspace_admin FOR UPDATE",
            (() => people.DeactivateAsync(omar.Id, Ct), () => people.RemoveWorkspaceAdminAsync(_workspace.Admin.Id, Ct)));

        Assert.Equal((null, Refusal.LastAdminWithPassword), (first, second));
    }

    [Fact]
    public async Task Disconnecting_is_listed_once_and_only_a_workspace_admin_may()
    {
        CookieContainer sara = new();
        await Server.SignInThroughProviderAsync(sara, SARA);
        await TestWorkspace.AssertRefusedAsync(Refusal.WorkspaceAdminsOnly, () => Server.Api<ISignInProviderService>(sara).DisconnectAsync(Ct));

        await Settings.DisconnectAsync(Ct);
        await Settings.DisconnectAsync(Ct);

        IReadOnlyList<SettingChange> changes = await Server.Api<IOrganisationSettingsService>(Admin).GetChangesAsync(Ct);
        Assert.Equal([OrganisationSetting.SignInProvider, OrganisationSetting.SignInProvider], changes.Select(change => change.Setting));
        Assert.Equal(FakeSignInProvider.ISSUER, changes[0].From[0]);
        Assert.Empty(changes[0].To);
    }

    /// <summary>Fails unless disconnecting is refused with <paramref name="missing" />, which the settings say beforehand.</summary>
    private async Task AssertKeptAsync(Refusal missing)
    {
        Assert.Equal([missing], (await Settings.GetSettingsAsync(Ct)).DisconnectRefusals);
        await TestWorkspace.AssertRefusedAsync(missing, () => Settings.DisconnectAsync(Ct));
        Assert.NotNull((await Settings.GetSettingsAsync(Ct)).Provider);
    }

    /// <summary>Adds Noor, a workspace admin with a session and no password.</summary>
    private async Task<TestWorkspace.Member> AddAdminWithoutPasswordAsync()
    {
        TestWorkspace.Member noor = await _workspace.AddAdminAsync("Noor Saleh");
        await using HasanaDbContext db = Server.OpenDatabase();
        await db.People.Where(person => person.Id == noor.Id).ExecuteUpdateAsync(update => update.SetProperty(person => person.PasswordHash, (string?)null), Ct);
        return noor;
    }

    /// <summary>Has <paramref name="admin" /> deactivate Huda, or take the workspace admin role from them.</summary>
    private Task LoseHudaAsync(TestWorkspace.Member admin, bool isDeactivated)
    {
        IPersonService people = Server.Api<IPersonService>(admin.Browser);
        return isDeactivated ? people.DeactivateAsync(_workspace.Admin.Id, Ct) : people.RemoveWorkspaceAdminAsync(_workspace.Admin.Id, Ct);
    }

    private async Task SwitchToGroupsAsync()
    {
        await MapAdminsAsync();
        await Server.SignInThroughProviderAsync(Admin, HUDA);
        await SwitchAsync();
    }

    /// <summary>Gives this test an organisation row that no other test locks.</summary>
    private async Task OwnOrganisationAsync()
    {
        await using HasanaDbContext db = Server.OpenDatabase();
        await db.Organisations.ExecuteUpdateAsync(update => update.SetProperty(organisation => organisation.Name, "Al Noor Studio"), Ct);
    }

    private Task MapAdminsAsync() => Server.Api<ITeamSourceService>(Admin).MapGroupAsync(new GroupMappingForm { Group = "administrators", IsWorkspaceAdmin = true }, Ct);

    private Task SwitchAsync() => Server.Api<ITeamSourceService>(Admin).SwitchAsync(new TeamSourceSwitch { Source = TeamSource.ProviderGroups }, Ct);

    private Task<SignInState> StateAsync(CookieContainer browser) => Server.Api<ISignInService>(browser).GetStateAsync(Ct);
}
