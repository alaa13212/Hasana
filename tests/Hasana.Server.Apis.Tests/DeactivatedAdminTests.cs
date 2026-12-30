using Hasana.Application.Activity;
using Hasana.Application.Agents;
using Hasana.Application.Branding;
using Hasana.Application.GitHub;
using Hasana.Application.Invites;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Settings;
using Hasana.Application.SignIn;
using Hasana.Application.TeamSources;
using Hasana.Application.Teams;
using Hasana.Domain.Agents;
using Hasana.Domain.Organisations;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Hasana.Server.Apis.Tests;

/// <summary>Sara, a workspace admin whom Huda deactivates while Sara's session still lives.</summary>
public sealed class DeactivatedAdminTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const string ORGANISATION_HELD = "FOR UPDATE";
    private const string SETTINGS_READ = "o.member_capacity";
    private const string INVITES_READ = "FROM invites";
    private const string INVITE_ADDED = "INSERT INTO invites";
    private const string MAPPINGS_READ = "FROM group_mappings";
    private const string CONNECTIONS_READ = "FROM agent_connections";
    private const string PROVIDER_READ = "FROM sign_in_providers";
    private const string GITHUB_READ = "FROM git_hub_connections";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly BeforeQuery _organisationHeld = new(ORGANISATION_HELD);
    private readonly BeforeQuery _settingsRead = new(SETTINGS_READ);
    private readonly BeforeQuery _invitesRead = new(INVITES_READ);
    private readonly BeforeQuery _inviteAdded = new(INVITE_ADDED);
    private readonly BeforeQuery _mappingsRead = new(MAPPINGS_READ);
    private readonly BeforeQuery _connectionsRead = new(CONNECTIONS_READ);
    private readonly BeforeQuery _providerRead = new(PROVIDER_READ);
    private readonly BeforeQuery _gitHubRead = new(GITHUB_READ);

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _sara = null!;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAloneAsync(postgres);
        _workspace.Server.Intercept(_organisationHeld, _settingsRead, _invitesRead, _inviteAdded, _mappingsRead, _connectionsRead, _providerRead, _gitHubRead);
        _sara = await _workspace.AddAdminAsync("Sara Al-Qahtani");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_deactivated_admin_cannot_look_at_or_change_how_people_sign_in()
    {
        await As<ISignInProviderService>(_workspace.Admin).ConnectAsync(SignInProviderTests.Form(), Ct);
        await SetProviderSubjectAsync();
        await DeactivateSaraAsync();
        ISignInProviderService provider = As<ISignInProviderService>(_sara);

        await TestWorkspace.AssertRefusedAsync(Refusal.WorkspaceAdminsOnly, () => provider.GetSettingsAsync(Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.WorkspaceAdminsOnly, () => provider.ConnectAsync(Replacement(), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.WorkspaceAdminsOnly, () => provider.SwitchPasswordSignInAsync(new PasswordSignInSwitch { IsOn = false }, Ct));

        SignInProviderSettings settings = await As<ISignInProviderService>(_workspace.Admin).GetSettingsAsync(Ct);
        Assert.Equal((FakeSignInProvider.CLIENT_ID, true), (settings.Provider?.ClientId, settings.IsPasswordSignInOn));
        Assert.False((await As<ISignInService>(_sara).GetStateAsync(Ct)).Person?.IsWorkspaceAdmin);
    }

    [Fact]
    public async Task A_deactivated_admin_cannot_invite_anyone()
    {
        SentInvite waiting = await As<IInviteService>(_workspace.Admin).InviteAsync(InviteTests.Form(), Ct);
        await DeactivateSaraAsync();
        IInviteService invites = As<IInviteService>(_sara);

        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => invites.ListAsync(Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => invites.InviteAsync(InviteTests.Form(form => form.Email = "noor@alnoor.example"), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => invites.ResendAsync(waiting.Id, Ct));

        Assert.Equal(waiting.Id, Assert.Single(await As<IInviteService>(_workspace.Admin).ListAsync(Ct)).Id);
        await As<IInviteService>(_workspace.Admin).OpenAsync(waiting.Token, Ct);
    }

    [Fact]
    public async Task A_deactivated_admin_cannot_run_the_workspace()
    {
        long art = await _workspace.CreateTeamAsync("Art");
        TestWorkspace.Member mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Lead));
        long secret = await mona.CreateProjectAsync("Reorganisation", (art, ItemVisibility.Private));
        await _workspace.Server.Agents.ConnectAsync(mona.Browser, AgentAccess.ReadOnly);
        long monasAgent = Assert.Single((await As<IAgentConnectionService>(_workspace.Admin).GetAllAsync(Ct)).Connections).Id;
        await DeactivateSaraAsync();

        Refusal?[] outcomes =
        [
            await TestWorkspace.OutcomeAsync(() => As<ITeamSourceService>(_sara).MapGroupAsync(AdminGroup(), Ct)),
            await TestWorkspace.OutcomeAsync(() => As<IOrganisationSettingsService>(_sara).ChangeAsync(ChangedSettings(), Ct)),
            await TestWorkspace.OutcomeAsync(() => As<IGitHubService>(_sara).SaveKeysAsync(GitHubTests.Keys(), Ct)),
            await TestWorkspace.OutcomeAsync(() => As<ITaskActivityService>(_sara).GetByAgentsAsync(new AgentActivityQuery { PersonId = mona.Id }, Ct)),
            await TestWorkspace.OutcomeAsync(() => As<IAgentConnectionService>(_sara).RevokeAsync(monasAgent, Ct)),
            await TestWorkspace.OutcomeAsync(() => _sara.Teams.CreateTeamAsync(new NewTeamForm { Name = "Sara's own" }, Ct)),
            await TestWorkspace.OutcomeAsync(() => _sara.Teams.SetMemberAsync(new MembershipForm { TeamId = art, PersonId = mona.Id, Role = TeamRole.Guest }, Ct)),
            await TestWorkspace.OutcomeAsync(() => _sara.Projects.GetProjectAsync(new ProjectQuery { ProjectId = secret }, Ct)),
            await TestWorkspace.OutcomeAsync(() => As<IPersonService>(_sara).DeactivateAsync(_workspace.Admin.Id, Ct)),
        ];

        Assert.Equal(
            [
                Refusal.NotWorkspaceAdmin, Refusal.NotWorkspaceAdmin, Refusal.NotWorkspaceAdmin, Refusal.NotWorkspaceAdmin, Refusal.UnknownAgentConnection,
                Refusal.TeamCreationNotAllowed, Refusal.MembershipChangeNotAllowed, Refusal.UnknownProject, Refusal.NotWorkspaceAdmin,
            ],
            outcomes);
    }

    [Fact]
    public async Task An_admin_deactivated_while_the_provider_answers_does_not_replace_it()
    {
        _workspace.Server.Provider.WhileConfigurationIsRead = DeactivateSaraDirectlyAsync;

        await TestWorkspace.AssertRefusedAsync(Refusal.WorkspaceAdminsOnly, () => As<ISignInProviderService>(_sara).ConnectAsync(Replacement(), Ct));

        Assert.Null((await As<ISignInProviderService>(_workspace.Admin).GetSettingsAsync(Ct)).Provider);
    }

    [Fact]
    public async Task An_admin_deactivated_while_they_invite_sends_nothing()
    {
        SentInvite waiting = await As<IInviteService>(_workspace.Admin).InviteAsync(InviteTests.Form(), Ct);
        _invitesRead.Run(DeactivateSaraDirectlyAsync);

        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => As<IInviteService>(_sara).ResendAsync(waiting.Id, Ct));

        await As<IInviteService>(_workspace.Admin).OpenAsync(waiting.Token, Ct);
    }

    [Fact]
    public async Task An_admin_deactivated_while_they_change_the_workspace_changes_nothing()
    {
        await As<ISignInProviderService>(_workspace.Admin).ConnectAsync(SignInProviderTests.Form(), Ct);
        await _workspace.Server.Agents.ConnectAsync(_workspace.Admin.Browser);
        long client = Assert.Single((await As<IAgentConnectionService>(_workspace.Admin).GetAllAsync(Ct)).Connections).ClientId;
        long mapping = Assert.Single((await As<ITeamSourceService>(_workspace.Admin).MapGroupAsync(new GroupMappingForm { Group = "directory-admins", IsWorkspaceAdmin = true }, Ct)).Mappings).Id;
        await _workspace.Server.SignInThroughProviderAsync(_sara.Browser, new ProviderAccount("sara-at-provider", _sara.Email, Groups: ["directory-admins"]));

        Refusal?[] outcomes =
        [
            await DeactivatedMidwayAsync(_providerRead, () => As<ISignInProviderService>(_sara).SwitchPasswordSignInAsync(new PasswordSignInSwitch { IsOn = true }, Ct)),
            await DeactivatedMidwayAsync(_mappingsRead, () => As<ITeamSourceService>(_sara).MapGroupAsync(AdminGroup(), Ct)),
            await DeactivatedMidwayAsync(_mappingsRead, () => As<ITeamSourceService>(_sara).UnmapGroupAsync(mapping, Ct)),
            await DeactivatedMidwayAsync(_organisationHeld, () => As<ITeamSourceService>(_sara).SwitchAsync(new TeamSourceSwitch { Source = TeamSource.ProviderGroups }, Ct)),
            await DeactivatedMidwayAsync(_settingsRead, () => As<IOrganisationSettingsService>(_sara).ChangeAsync(ChangedSettings(), Ct)),
            await DeactivatedMidwayAsync(_organisationHeld, () => As<IOrganisationBrandingService>(_sara).ChangeAsync(new BrandingForm { Name = "Sara's own" }, Ct)),
            await DeactivatedMidwayAsync(_connectionsRead, () => As<IAgentConnectionService>(_sara).BlockClientAsync(client, Ct)),
            await DeactivatedMidwayAsync(_gitHubRead, () => As<IGitHubService>(_sara).SaveKeysAsync(GitHubTests.Keys(), Ct)),
        ];

        Assert.Equal([Refusal.WorkspaceAdminsOnly, .. Enumerable.Repeat<Refusal?>(Refusal.NotWorkspaceAdmin, outcomes.Length - 1)], outcomes);
        TeamSourceSettings source = await As<ITeamSourceService>(_workspace.Admin).GetAsync(Ct);
        Assert.Equal((TeamSource.Hasana, mapping), (source.Source, Assert.Single(source.Mappings).Id));
        Assert.Equal([OrganisationSetting.GroupMapping, OrganisationSetting.SignInProvider], (await As<IOrganisationSettingsService>(_workspace.Admin).GetChangesAsync(Ct)).Select(change => change.Setting));
        Assert.Null((await As<IGitHubService>(_workspace.Admin).GetSettingsAsync(Ct)).App);
        Assert.NotEqual("Sara's own", (await As<IOrganisationBrandingService>(_workspace.Admin).GetAsync(Ct)).Name);
        Assert.Empty((await As<IAgentConnectionService>(_workspace.Admin).GetAllAsync(Ct)).Blocked);
    }

    [Fact]
    public async Task Deactivating_an_admin_waits_for_what_they_are_saving()
    {
        string? failure = null;
        _inviteAdded.Run(async () =>
        {
            await using HasanaDbContext db = _workspace.OpenDatabase();
            await db.Database.OpenConnectionAsync(Ct);
            await db.Database.ExecuteSqlAsync($"SET lock_timeout = '200ms'", Ct);
            failure = (await Record.ExceptionAsync(() => SetDeactivatedAsync(db, HasanaServer.START)) as PostgresException)?.SqlState;
            await db.Database.ExecuteSqlAsync($"RESET lock_timeout", Ct);
        });

        await As<IInviteService>(_sara).InviteAsync(InviteTests.Form(), Ct);

        Assert.Equal(PostgresErrorCodes.LockNotAvailable, failure);
    }

    private static SignInProviderForm Replacement() => SignInProviderTests.Form(form => form.ClientId = "saras-own-client");

    private static GroupMappingForm AdminGroup() => new() { Group = "saras-friends", IsWorkspaceAdmin = true };

    private static OrganisationSettingsForm ChangedSettings()
    {
        OrganisationSettingsForm form = new OrganisationSettings { TimeZone = "Asia/Riyadh", WorkWeek = [DayOfWeek.Sunday] }.ToForm();
        form.AttachmentSizeLimitMegabytes--;
        return form;
    }

    private T As<T>(TestWorkspace.Member member) where T : notnull => _workspace.Server.Api<T>(member.Browser);

    private Task DeactivateSaraAsync() => As<IPersonService>(_workspace.Admin).DeactivateAsync(_sara.Id, Ct);

    private async Task DeactivateSaraDirectlyAsync()
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await SetDeactivatedAsync(db, HasanaServer.START);
    }

    /// <summary>What <paramref name="change" /> of Sara's is refused for when Sara, active until then, is deactivated at <paramref name="moment" />; null when it was accepted.</summary>
    private async Task<Refusal?> DeactivatedMidwayAsync(BeforeQuery moment, Func<Task> change)
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await SetDeactivatedAsync(db, null);
        moment.Run(DeactivateSaraDirectlyAsync);
        return await TestWorkspace.OutcomeAsync(change);
    }

    private Task SetDeactivatedAsync(HasanaDbContext db, DateTimeOffset? at) =>
        db.People.Where(person => person.Id == _sara.Id).ExecuteUpdateAsync(setters => setters.SetProperty(person => person.DeactivatedAt, at), Ct);

    /// <summary>Links Sara to an account at the provider, as her first sign-in through it does.</summary>
    private async Task SetProviderSubjectAsync()
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await db.People.Where(person => person.Id == _sara.Id).ExecuteUpdateAsync(setters => setters.SetProperty(person => person.ProviderSubject, "sara-at-provider"), Ct);
    }
}
