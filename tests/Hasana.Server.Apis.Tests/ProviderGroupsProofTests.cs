using System.Net;
using Hasana.Application.Refusals;
using Hasana.Application.Settings;
using Hasana.Application.SignIn;
using Hasana.Application.TeamSources;
using Hasana.Domain.Organisations;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

/// <summary>That a workspace admin takes the provider's groups as the Team source only after their own sign-in showed it leaves them an admin, and the way back for a workspace without one.</summary>
public sealed class ProviderGroupsProofTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly ProviderAccount HUDA = new("huda-at-provider", "huda@alnoor.example", Name: "Huda Al-Harbi", Groups: ["administrators", "everyone"]);

    /// <summary>The longest a command takes that waits for nobody.</summary>
    private static readonly TimeSpan COMMAND_TIMEOUT = TimeSpan.FromSeconds(20);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HasanaSession _server = null!;
    private CookieContainer _admin = null!;
    private ITeamSourceService _source = null!;

    public async ValueTask InitializeAsync()
    {
        _server = HasanaServer.Start(postgres);
        _admin = await SignInProviderTests.SetUpAsync(_server);
        await SignInProviderTests.ConnectAsync(_server, _admin);
        _source = _server.Api<ITeamSourceService>(_admin);
    }

    public async ValueTask DisposeAsync() => await _server.DisposeAsync();

    [Fact]
    public async Task An_admin_who_has_not_signed_in_through_the_provider_cannot_switch_to_its_groups()
    {
        await MapAdminsAsync("administrators");

        await AssertNotProvenAsync();
    }

    [Fact]
    public async Task A_mistyped_admin_group_is_not_switched_to_and_the_right_one_mapped_since_the_sign_in_is()
    {
        await _server.SignInThroughProviderAsync(_admin, HUDA);
        await MapAdminsAsync("admins");
        await AssertNotProvenAsync();

        await MapAdminsAsync("administrators");

        Assert.True((await _source.GetAsync(Ct)).IsAskerInAdminGroup);
        Assert.Equal(TeamSource.ProviderGroups, (await SwitchAsync()).Source);
        await _server.SignInThroughProviderAsync(_admin, HUDA);
        Assert.True((await StateAsync(_admin)).Person?.IsWorkspaceAdmin);
    }

    [Fact]
    public async Task A_mapping_removed_since_the_sign_in_no_longer_counts()
    {
        await MapAdminsAsync("administrators");
        await MapAdminsAsync("admins");
        await _server.SignInThroughProviderAsync(_admin, HUDA);
        Assert.True((await _source.GetAsync(Ct)).IsAskerInAdminGroup);

        await _source.UnmapGroupAsync(await MappingIdAsync("administrators"), Ct);

        await AssertNotProvenAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Only_the_groups_of_the_last_sign_in_count(bool isClaimLeftOut)
    {
        await MapAdminsAsync("administrators");
        await _server.SignInThroughProviderAsync(_admin, HUDA);

        await _server.SignInThroughProviderAsync(_admin, HUDA with { Groups = isClaimLeftOut ? null : ["everyone"] });

        await AssertNotProvenAsync();
    }

    [Fact]
    public async Task A_group_mapped_only_to_a_team_and_the_groups_of_somebody_else_prove_nothing()
    {
        await MapAdminsAsync("directors");
        await _server.SignInThroughProviderAsync(_admin, HUDA);
        await _server.SignInThroughProviderAsync(new CookieContainer(), new ProviderAccount("sara-at-provider", "sara@alnoor.example", Groups: ["directors"]));

        await AssertNotProvenAsync();
    }

    [Fact]
    public async Task An_admin_whose_own_domain_was_taken_out_since_their_sign_in_cannot_switch()
    {
        await MapAdminsAsync("administrators");
        await _server.SignInThroughProviderAsync(_admin, HUDA);
        await AllowOnlyAnotherDomainAsync();

        TeamSourceSettings settings = await _source.GetAsync(Ct);

        Assert.Equal((false, true), (settings.IsAskerAllowed, settings.IsAskerInAdminGroup));
        await TestWorkspace.AssertRefusedAsync(Refusal.OwnDomainNotAllowed, SwitchAsync);
        Assert.Equal(TeamSource.Hasana, (await _source.GetAsync(Ct)).Source);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_admins_domain_taken_out_while_the_groups_are_switched_to_never_leaves_nobody_who_gets_in(bool isSwitchFirst)
    {
        await MapAdminsAsync("administrators");
        await _server.SignInThroughProviderAsync(_admin, HUDA);
        Func<Task> turn = SwitchAsync;
        Func<Task> takeOut = AllowOnlyAnotherDomainAsync;

        (Refusal? first, Refusal? second) = await _server.InTurnAsync($"SELECT 1 FROM sign_in_providers FOR UPDATE", isSwitchFirst ? (turn, takeOut) : (takeOut, turn));

        Assert.Equal((null, isSwitchFirst ? Refusal.NoAdminCouldSignIn : Refusal.OwnDomainNotAllowed), (first, second));
    }

    [Fact]
    public async Task A_first_call_that_something_else_holds_up_on_its_way_still_goes_first()
    {
        await MapAdminsAsync("administrators");
        await _server.SignInThroughProviderAsync(_admin, HUDA);
        await using HasanaDbContext rival = _server.OpenDatabase();
        await using IDbContextTransaction held = await rival.Database.BeginTransactionAsync(Ct);
        await rival.HoldOrganisationAsync(Ct);

        Task<(Refusal? First, Refusal? Second)> outcomes = _server.InTurnAsync($"SELECT 1 FROM sign_in_providers FOR UPDATE", (SwitchAsync, AllowOnlyAnotherDomainAsync));
        await _server.WaitForBlockedByAsync(rival);
        await _server.LetQueueAsync(2);
        await held.CommitAsync(Ct);

        Assert.Equal((null, Refusal.NoAdminCouldSignIn), await outcomes);
    }

    [Fact]
    public async Task Another_provider_has_the_admin_sign_in_again_first()
    {
        await MapAdminsAsync("administrators");
        await _server.SignInThroughProviderAsync(_admin, HUDA);

        await ProviderRefreshTokenTests.ReplaceWithGoogleAsync(_server, _admin);

        await AssertNotProvenAsync();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_admin_group_removed_while_its_groups_are_switched_to_never_leaves_the_workspace_without_one(bool isSwitchFirst)
    {
        await MapAdminsAsync("administrators");
        await _server.SignInThroughProviderAsync(_admin, HUDA);
        long mapping = await MappingIdAsync("administrators");
        Func<Task> turn = SwitchAsync;
        Func<Task> remove = () => _source.UnmapGroupAsync(mapping, Ct);

        (Refusal? first, Refusal? second) = await _server.InTurnAsync($"SELECT 1 FROM organisations FOR UPDATE", isSwitchFirst ? (turn, remove) : (remove, turn));

        Assert.Equal((null, Refusal.NoAdminGroupMapped), (first, second));
    }

    [Fact]
    public async Task With_no_admin_left_admin_link_makes_the_person_with_the_email_one_and_says_so()
    {
        await LoseEveryAdminAsync();
        StringWriter nobody = new();
        Assert.Equal(ExitCodes.FAILURE, await _server.RunAdminLinkAsync(nobody));
        Assert.Equal($"Hasana has no active workspace admin. Give the email of an active person to make them one.{Environment.NewLine}", nobody.ToString());
        StringWriter output = new();

        Assert.Equal(ExitCodes.SUCCESS, await _server.RunAdminLinkAsync(output, "Huda@alnoor.example", "https://hasana.alnoor.example/"));

        Assert.StartsWith("Hasana had no active workspace admin, so Huda Al-Harbi <huda@alnoor.example> is now one.", output.ToString());
        CookieContainer browser = new();
        string token = output.ToString().Split('/', StringSplitOptions.TrimEntries)[^1];
        await _server.Api<ISignInService>(browser).SignInWithAdminSignInLinkAsync(new OpenedAdminSignInLink { Token = token }, Ct);
        await _server.Api<ITeamSourceService>(browser).SwitchAsync(new TeamSourceSwitch { Source = TeamSource.Hasana }, Ct);
        Assert.True((await StateAsync(browser)).Person?.IsWorkspaceAdmin);
    }

    [Fact]
    public async Task The_admin_whom_a_link_made_one_stands_in_the_change_list_in_their_own_name()
    {
        await LoseEveryAdminAsync();

        await _server.RunAsync(async () =>
        {
            await using AsyncServiceScope scope = _server.Services.CreateAsyncScope();
            Assert.True((await scope.ServiceProvider.GetRequiredService<IAdminSignInLinkService>().IssueAsync(HUDA.Email, Ct))!.IsMadeAdmin);
        });

        IReadOnlyList<SettingChange> changes = await _server.Api<IOrganisationSettingsService>(_admin).GetChangesAsync(Ct);
        SettingChange made = Assert.Single(changes, change => change.Setting == OrganisationSetting.WorkspaceAdmin);
        Assert.Equal("Huda Al-Harbi", made.ChangedBy);
        Assert.Equal(["Huda Al-Harbi", "NotWorkspaceAdmin"], made.From);
        Assert.Equal(["Huda Al-Harbi", "WorkspaceAdmin"], made.To);
    }

    [Fact]
    public async Task With_no_admin_left_admin_link_makes_no_deactivated_or_unknown_person_one()
    {
        await LoseEveryAdminAsync();
        await using HasanaDbContext db = _server.OpenDatabase();
        await db.People.ExecuteUpdateAsync(update => update.SetProperty(person => person.DeactivatedAt, _server.Clock.GetUtcNow()), Ct);

        Assert.Equal(ExitCodes.FAILURE, await _server.RunAdminLinkAsync(new StringWriter(), SetupTests.ADMIN_EMAIL));
        Assert.Equal(ExitCodes.FAILURE, await _server.RunAdminLinkAsync(new StringWriter(), "nobody@alnoor.example"));

        Assert.False(await db.People.AnyAsync(person => person.IsWorkspaceAdmin, Ct));
    }

    [Fact]
    public async Task Of_two_runs_of_admin_link_at_once_for_different_people_only_one_makes_an_admin()
    {
        await _server.SignInThroughProviderAsync(new CookieContainer(), new ProviderAccount("sara-at-provider", "sara@alnoor.example", Groups: []));
        await LoseEveryAdminAsync();
        bool? isHudaMade = null;
        bool? isSaraMade = null;

        await _server.InTurnAsync($"SELECT 1 FROM organisations FOR UPDATE", (
            () => IssueAsync(HUDA.Email, isMade => isHudaMade = isMade),
            () => IssueAsync("sara@alnoor.example", isMade => isSaraMade = isMade)));

        Assert.Equal((true, false), (isHudaMade, isSaraMade));
        await using HasanaDbContext db = _server.OpenDatabase();
        Assert.Equal([HUDA.Email], await db.People.Where(person => person.IsWorkspaceAdmin).Select(person => person.Email).ToListAsync(Ct));

        Task IssueAsync(string email, Action<bool> tell) => _server.RunAsync(async () =>
        {
            await using AsyncServiceScope scope = _server.Services.CreateAsyncScope();
            IssuedAdminSignInLink? link = await scope.ServiceProvider.GetRequiredService<IAdminSignInLinkService>().IssueAsync(email, Ct);
            tell(link is { IsMadeAdmin: true });
        });
    }

    [Fact]
    public async Task Admin_link_waits_for_no_change_to_the_organisation_of_another_test()
    {
        await LoseEveryAdminAsync();
        await using HasanaSession other = HasanaServer.Start(postgres);
        await SignInProviderTests.SetUpAsync(other);
        await using HasanaDbContext db = other.OpenDatabase();
        await using IDbContextTransaction held = await db.Database.BeginTransactionAsync(Ct);
        await db.HoldOrganisationAsync(Ct);

        Assert.Equal(ExitCodes.SUCCESS, await _server.RunAdminLinkAsync(new StringWriter(), HUDA.Email).WaitAsync(COMMAND_TIMEOUT, Ct));
    }

    /// <summary>Has the directory take the only workspace admin out of the admin group after its groups became the Team source.</summary>
    private async Task LoseEveryAdminAsync()
    {
        await MapAdminsAsync("administrators");
        await _server.SignInThroughProviderAsync(_admin, HUDA);
        await SwitchAsync();
        await _server.SignInThroughProviderAsync(_admin, HUDA with { Groups = ["everyone"] });
    }

    private async Task AssertNotProvenAsync()
    {
        Assert.False((await _source.GetAsync(Ct)).IsAskerInAdminGroup);
        await TestWorkspace.AssertRefusedAsync(Refusal.NotInAdminGroup, SwitchAsync);
        Assert.Equal(TeamSource.Hasana, (await _source.GetAsync(Ct)).Source);
    }

    private Task AllowOnlyAnotherDomainAsync() =>
        _server.Api<ISignInProviderService>(_admin).ConnectAsync(SignInProviderTests.Form(form => form.AllowedDomains = "elsewhere.example"), Ct);

    private Task<TeamSourceSettings> SwitchAsync() => _source.SwitchAsync(new TeamSourceSwitch { Source = TeamSource.ProviderGroups }, Ct);

    private Task<TeamSourceSettings> MapAdminsAsync(string group) => _source.MapGroupAsync(new GroupMappingForm { Group = group, IsWorkspaceAdmin = true }, Ct);

    private async Task<long> MappingIdAsync(string group) => (await _source.GetAsync(Ct)).Mappings.Single(mapping => mapping.Group == group).Id;

    private Task<SignInState> StateAsync(CookieContainer browser) => _server.Api<ISignInService>(browser).GetStateAsync(Ct);
}
