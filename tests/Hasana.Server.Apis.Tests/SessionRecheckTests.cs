using System.Net;
using Hasana.RemoteService;
using Hasana.Application.Invites;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;

namespace Hasana.Server.Apis.Tests;

public sealed class SessionRecheckTests(PostgresContainer postgres)
{
    private static readonly TimeSpan RECHECK = TimeSpan.FromMinutes(30);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_deactivated_person_cannot_sign_in_with_their_password_at_once()
    {
        await using HasanaServer server = await HasanaServer.StartAsync(postgres);
        CookieContainer admin = await SignInProviderTests.SetUpAsync(server);
        await AddOmarAsync(server, admin);
        await DeactivateOmarAsync(server, admin);
        ISignInService signIn = server.Api<ISignInService>(new CookieContainer());

        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(() => signIn.SignInAsync(OmarsPassword(), Ct));

        Assert.Equal(Refusal.PersonDeactivated, refusal.Reason);
        Assert.Null((await signIn.GetStateAsync(Ct)).Person);
    }

    [Fact]
    public async Task A_deactivated_person_with_the_wrong_password_is_told_only_that_it_is_wrong()
    {
        await using HasanaServer server = await HasanaServer.StartAsync(postgres);
        CookieContainer admin = await SignInProviderTests.SetUpAsync(server);
        await AddOmarAsync(server, admin);
        await DeactivateOmarAsync(server, admin);
        ISignInService signIn = server.Api<ISignInService>(new CookieContainer());

        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(() =>
            signIn.SignInAsync(OmarsPassword() with { Password = "not the right password" }, Ct));

        Assert.Equal(Refusal.WrongEmailOrPassword, refusal.Reason);
    }

    [Fact]
    public async Task The_session_of_a_deactivated_person_ends_at_the_next_re_check_within_30_minutes()
    {
        await using HasanaServer server = await HasanaServer.StartAsync(postgres);
        CookieContainer admin = await SignInProviderTests.SetUpAsync(server);
        CookieContainer omar = await AddOmarAsync(server, admin);
        ISignInService omarsSignIn = server.Api<ISignInService>(omar);
        await DeactivateOmarAsync(server, admin);

        server.Clock.Advance(RECHECK - TimeSpan.FromSeconds(1));
        Assert.NotNull((await omarsSignIn.GetStateAsync(Ct)).Person);

        server.Clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Null((await omarsSignIn.GetStateAsync(Ct)).Person);
    }

    [Fact]
    public async Task A_failed_re_check_answers_the_members_next_call_with_401_so_they_go_straight_to_sign_in()
    {
        await using HasanaServer server = await HasanaServer.StartAsync(postgres);
        CookieContainer admin = await SignInProviderTests.SetUpAsync(server);
        CookieContainer omar = await AddOmarAsync(server, admin);
        await DeactivateOmarAsync(server, admin);
        server.Clock.Advance(RECHECK);

        RemoteServiceException ended = await Assert.ThrowsAsync<RemoteServiceException>(() => server.Api<IInviteService>(omar).ListAsync(Ct));

        Assert.Equal((int)HttpStatusCode.Unauthorized, ended.StatusCode);
    }

    [Fact]
    public async Task A_session_that_passes_its_re_checks_never_ends_for_being_idle()
    {
        await using HasanaServer server = await HasanaServer.StartAsync(postgres);
        ISignInService signIn = await SignedInAdminAsync(server);

        server.Clock.Advance(TimeSpan.FromHours(5));
        Assert.NotNull((await signIn.GetStateAsync(Ct)).Person);
        server.Clock.Advance(RECHECK + TimeSpan.FromMinutes(1));
        Assert.NotNull((await signIn.GetStateAsync(Ct)).Person);
        server.Clock.Advance(TimeSpan.FromDays(20));
        Assert.NotNull((await signIn.GetStateAsync(Ct)).Person);
    }

    [Fact]
    public async Task A_workspace_admin_cannot_deactivate_themselves_and_only_admins_deactivate()
    {
        await using HasanaServer server = await HasanaServer.StartAsync(postgres);
        CookieContainer admin = await SignInProviderTests.SetUpAsync(server);
        CookieContainer omar = await AddOmarAsync(server, admin);
        IPersonService admins = server.Api<IPersonService>(admin);
        IReadOnlyList<ListedPerson> people = await admins.ListAsync(Ct);
        long adminId = people.Single(person => person.IsWorkspaceAdmin).Id;
        long omarId = people.Single(person => !person.IsWorkspaceAdmin).Id;

        RefusedException self = await Assert.ThrowsAsync<RefusedException>(() => admins.DeactivateAsync(adminId, Ct));
        RefusedException member = await Assert.ThrowsAsync<RefusedException>(() => server.Api<IPersonService>(omar).DeactivateAsync(adminId, Ct));
        RefusedException unknown = await Assert.ThrowsAsync<RefusedException>(() => admins.DeactivateAsync(omarId + 100, Ct));

        Assert.Equal(Refusal.CannotDeactivateYourself, self.Reason);
        Assert.Equal(Refusal.NotWorkspaceAdmin, member.Reason);
        Assert.Equal(Refusal.UnknownPerson, unknown.Reason);
        Assert.All(await admins.ListAsync(Ct), person => Assert.False(person.IsDeactivated));
    }

    [Fact]
    public async Task Deactivating_a_person_shows_in_the_list_of_people()
    {
        await using HasanaServer server = await HasanaServer.StartAsync(postgres);
        CookieContainer admin = await SignInProviderTests.SetUpAsync(server);
        await AddOmarAsync(server, admin);

        await DeactivateOmarAsync(server, admin);

        IReadOnlyList<ListedPerson> people = await server.Api<IPersonService>(admin).ListAsync(Ct);
        Assert.Equal(["Huda Al-Harbi", "Omar Haddad"], people.Select(person => person.Name));
        Assert.Equal([false, true], people.Select(person => person.IsDeactivated));
    }

    /// <summary>The sign-in service of a browser signed in as the workspace admin of a set-up install.</summary>
    private static async Task<ISignInService> SignedInAdminAsync(HasanaServer server)
    {
        CookieContainer admin = await SignInProviderTests.SetUpAsync(server);
        return server.Api<ISignInService>(admin);
    }

    /// <summary>Invites Omar through the workspace admin in <paramref name="admin" /> and signs him in; his browser.</summary>
    private static async Task<CookieContainer> AddOmarAsync(HasanaServer server, CookieContainer admin)
    {
        SentInvite sent = await server.Api<IInviteService>(admin).InviteAsync(InviteTests.Form(), Ct);
        CookieContainer omar = new();
        await server.Api<IInviteService>(omar).AcceptAsync(InviteTests.Accept(sent.Token), Ct);
        return omar;
    }

    private static async Task DeactivateOmarAsync(HasanaServer server, CookieContainer admin)
    {
        IPersonService people = server.Api<IPersonService>(admin);
        long omarId = (await people.ListAsync(Ct)).Single(person => !person.IsWorkspaceAdmin).Id;
        await people.DeactivateAsync(omarId, Ct);
    }

    private static PasswordSignIn OmarsPassword() => new() { Email = InviteTests.INVITED_EMAIL, Password = InviteTests.INVITED_PASSWORD };
}
