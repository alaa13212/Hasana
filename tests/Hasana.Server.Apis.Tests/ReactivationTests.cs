using System.Net;
using Hasana.Application.Invites;
using Hasana.Application.PasswordResets;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

/// <summary>Omar, a member of Studio, is deactivated and reactivated.</summary>
public sealed class ReactivationTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly TimeSpan RECHECK = TimeSpan.FromMinutes(30);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _omar = null!;
    private long _studio;

    private IPersonService People => _workspace.Server.Api<IPersonService>(_workspace.Admin.Browser);

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAloneAsync(postgres);
        _studio = await _workspace.CreateTeamAsync("Studio");
        _omar = await _workspace.AddPersonToAsync("Omar Salem", (_studio, TeamRole.Dispatcher));
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_reactivated_person_signs_in_again_with_the_account_and_memberships_they_had()
    {
        await People.DeactivateAsync(_omar.Id, Ct);

        await People.ReactivateAsync(_omar.Id, Ct);

        ListedPerson omar = await FindOmarAsync();
        Assert.Equal((false, "Studio"), (omar.IsDeactivated, Assert.Single(omar.Teams).Name));
        CookieContainer browser = new();
        await SignInAsync(browser);
        Assert.Equal(_omar.Id, (await _workspace.Server.Api<ISignInService>(browser).GetStateAsync(Ct)).Person?.Id);
    }

    [Fact]
    public async Task A_reactivated_admin_is_an_admin_again()
    {
        TestWorkspace.Member noor = await _workspace.AddAdminAsync("Noor Al-Saud");
        await People.DeactivateAsync(noor.Id, Ct);

        await People.ReactivateAsync(noor.Id, Ct);

        Assert.True((await People.ListAsync(Ct)).Single(person => person.Id == noor.Id).IsWorkspaceAdmin);
    }

    [Fact]
    public async Task A_session_from_before_does_not_come_back()
    {
        ISignInService before = _workspace.Server.Api<ISignInService>(_omar.Browser);
        await People.DeactivateAsync(_omar.Id, Ct);
        await People.ReactivateAsync(_omar.Id, Ct);

        _workspace.Server.Clock.Advance(RECHECK);

        Assert.Null((await before.GetStateAsync(Ct)).Person);
    }

    [Fact]
    public async Task A_password_reset_link_from_before_does_not_come_back()
    {
        string token = await _workspace.CreateResetLinkAsync(_omar);
        await People.DeactivateAsync(_omar.Id, Ct);
        await People.ReactivateAsync(_omar.Id, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidPasswordResetLink,
            () => _workspace.Server.Api<IPasswordResetService>(new CookieContainer()).ResetAsync(new PasswordResetForm { Token = token, Password = SetupTests.PASSWORD }, Ct));
    }

    [Fact]
    public async Task An_admin_sign_in_link_from_before_does_not_come_back_and_none_is_issued_meanwhile()
    {
        TestWorkspace.Member noor = await _workspace.AddAdminAsync("Noor Al-Saud");
        (_, string token) = await AdminSignInLinkTests.IssueAsync(_workspace.Server, noor.Email);
        await People.DeactivateAsync(noor.Id, Ct);

        Assert.Equal(ExitCodes.FAILURE, await _workspace.Server.RunAdminLinkAsync(new StringWriter(), noor.Email));

        await People.ReactivateAsync(noor.Id, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidAdminSignInLink,
            () => _workspace.Server.Api<ISignInService>(new CookieContainer()).SignInWithAdminSignInLinkAsync(new OpenedAdminSignInLink { Token = token }, Ct));
    }

    [Fact]
    public async Task Reactivating_someone_active_leaves_their_session()
    {
        ISignInService session = _workspace.Server.Api<ISignInService>(_omar.Browser);
        await People.ReactivateAsync(_omar.Id, Ct);

        _workspace.Server.Clock.Advance(RECHECK);

        Assert.NotNull((await session.GetStateAsync(Ct)).Person);
    }

    [Fact]
    public async Task Only_a_workspace_admin_reactivates_and_only_someone_known()
    {
        TestWorkspace.Member sara = await _workspace.AddPersonAsync("Sara Al-Qahtani");
        await People.DeactivateAsync(_omar.Id, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => _workspace.Server.Api<IPersonService>(sara.Browser).ReactivateAsync(_omar.Id, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPerson, () => People.ReactivateAsync(TestWorkspace.UNKNOWN_ID, Ct));

        Assert.True((await FindOmarAsync()).IsDeactivated);
    }

    [Fact]
    public async Task The_list_counts_the_open_tasks_of_each_person_and_marks_those_yet_to_join()
    {
        TestWorkspace.Member lina = await _workspace.AddPersonToAsync("Lina Haddad", (_studio, TeamRole.Lead));
        long project = await lina.CreateProjectAsync("Atlas", _studio);
        await lina.AssignAsync(await lina.QuickAddAsync(project, "Draw the map"), _omar.Id);
        long done = await lina.QuickAddAsync(project, "Buy paper");
        await lina.AssignAsync(done, _omar.Id);
        await _workspace.SetStatusDirectlyAsync(done, WorkStatus.Done);
        await _workspace.Server.Api<IInviteService>(_workspace.Admin.Browser).InviteAsync(InviteTests.Form(), Ct);

        IReadOnlyList<ListedPerson> people = await People.ListAsync(Ct);

        Assert.Equal((1, false), people.Where(person => person.Id == _omar.Id).Select(person => (person.OpenTaskCount, person.IsYetToJoin)).Single());
        Assert.Equal((0, true), people.Where(person => person.Email == InviteTests.INVITED_EMAIL).Select(person => (person.OpenTaskCount, person.IsYetToJoin)).Single());
    }

    private async Task<ListedPerson> FindOmarAsync() => (await People.ListAsync(Ct)).Single(person => person.Id == _omar.Id);

    private Task SignInAsync(CookieContainer browser) =>
        _workspace.Server.Api<ISignInService>(browser).SignInAsync(new PasswordSignIn { Email = _omar.Email, Password = SetupTests.PASSWORD }, Ct);
}
