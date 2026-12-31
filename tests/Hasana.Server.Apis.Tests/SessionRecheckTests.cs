using System.Net;
using Hasana.Application.Invites;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Infrastructure.Database;
using Hasana.RemoteService;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Hasana.Server.Apis.Tests;

public sealed class SessionRecheckTests(PostgresContainer postgres)
{
    private static readonly TimeSpan RECHECK = TimeSpan.FromMinutes(30);

    private static readonly ProviderAccount SARA = new("sara-at-provider", "sara@alnoor.example", Name: "Sara Al-Qahtani");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_deactivated_person_cannot_sign_in_with_their_password_at_once()
    {
        await using HasanaSession server = postgres.SharedSession();
        CookieContainer admin = postgres.NewAdminBrowser();
        (string email, _) = await AddOmarAsync(server, admin);
        await DeactivateAsync(server.Api<IPersonService>(admin), email);
        ISignInService signIn = server.Api<ISignInService>(new CookieContainer());

        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(() => signIn.SignInAsync(PasswordFor(email), Ct));

        Assert.Equal(Refusal.PersonDeactivated, refusal.Reason);
        Assert.Null((await signIn.GetStateAsync(Ct)).Person);
    }

    [Fact]
    public async Task A_deactivated_person_with_the_wrong_password_is_told_only_that_it_is_wrong()
    {
        await using HasanaSession server = postgres.SharedSession();
        CookieContainer admin = postgres.NewAdminBrowser();
        (string email, _) = await AddOmarAsync(server, admin);
        await DeactivateAsync(server.Api<IPersonService>(admin), email);
        ISignInService signIn = server.Api<ISignInService>(new CookieContainer());

        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(() =>
            signIn.SignInAsync(PasswordFor(email) with { Password = "not the right password" }, Ct));

        Assert.Equal(Refusal.WrongEmailOrPassword, refusal.Reason);
    }

    [Fact]
    public async Task The_session_of_a_deactivated_person_ends_at_the_next_re_check_within_30_minutes()
    {
        await using HasanaSession server = postgres.SharedSession();
        CookieContainer admin = postgres.NewAdminBrowser();
        (string email, CookieContainer omar) = await AddOmarAsync(server, admin);
        ISignInService omarsSignIn = server.Api<ISignInService>(omar);
        await DeactivateAsync(server.Api<IPersonService>(admin), email);

        server.Clock.Advance(RECHECK - TimeSpan.FromSeconds(1));
        Assert.NotNull((await omarsSignIn.GetStateAsync(Ct)).Person);

        server.Clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Null((await omarsSignIn.GetStateAsync(Ct)).Person);
    }

    [Fact]
    public async Task A_failed_re_check_answers_the_members_next_call_with_401_so_they_go_straight_to_sign_in()
    {
        await using HasanaSession server = postgres.SharedSession();
        CookieContainer admin = postgres.NewAdminBrowser();
        (string email, CookieContainer omar) = await AddOmarAsync(server, admin);
        await DeactivateAsync(server.Api<IPersonService>(admin), email);
        server.Clock.Advance(RECHECK);

        RemoteServiceException ended = await Assert.ThrowsAsync<RemoteServiceException>(() => server.Api<IInviteService>(omar).ListAsync(Ct));

        Assert.Equal((int)HttpStatusCode.Unauthorized, ended.StatusCode);
    }

    [Fact]
    public async Task Every_browser_of_a_deactivated_person_is_told_so_at_whichever_call_comes_first_and_at_each_one_after()
    {
        await using HasanaSession server = postgres.SharedSession();
        CookieContainer admin = postgres.NewAdminBrowser();
        (string email, CookieContainer omar) = await AddOmarAsync(server, admin);
        await DeactivateAsync(server.Api<IPersonService>(admin), email);
        using HttpClient browser = server.CreateDefaultClient(new CookieContainerHandler(omar));
        Assert.False(await IsToldAsync(browser, "/"));
        server.Clock.Advance(RECHECK);

        Assert.True(await IsToldAsync(browser, "/"));
        Assert.True(await IsToldAsync(browser, "/api/app/SignInService/GetState"));
        Assert.True(await IsToldAsync(browser, "/api/app/InviteService/List"));
    }

    [Fact]
    public async Task A_browser_whose_session_merely_ended_or_that_never_had_one_is_not_told_of_a_deactivated_account()
    {
        await using HasanaSession server = postgres.SharedSession();
        CookieContainer admin = postgres.NewAdminBrowser();
        (string email, CookieContainer omar) = await AddOmarAsync(server, admin);
        await using (HasanaDbContext db = server.OpenDatabase())
            await db.People.Where(person => person.Email == email).ExecuteUpdateAsync(update => update.SetProperty(person => person.SessionVersion, person => person.SessionVersion + 1), Ct);

        server.Clock.Advance(RECHECK);
        using HttpClient ended = server.CreateDefaultClient(new CookieContainerHandler(omar));
        using HttpClient stranger = server.CreateDefaultClient(new CookieContainerHandler(new CookieContainer()));
        await DeactivateAsync(server.Api<IPersonService>(admin), email);

        Assert.False(await IsToldAsync(ended, "/api/app/SignInService/GetState"));
        Assert.False(await IsToldAsync(ended, "/api/app/SignInService/GetState"));
        Assert.False(await IsToldAsync(stranger, "/api/app/SignInService/GetState"));
    }

    [Fact]
    public async Task A_session_that_passes_its_re_checks_never_ends_for_being_idle()
    {
        await using HasanaSession server = postgres.SharedSession();
        ISignInService signIn = server.Api<ISignInService>(postgres.NewAdminBrowser());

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
        await using HasanaSession server = postgres.SharedSession();
        CookieContainer admin = postgres.NewAdminBrowser();
        (string email, CookieContainer omar) = await AddOmarAsync(server, admin);
        IPersonService admins = server.Api<IPersonService>(admin);
        IReadOnlyList<ListedPerson> people = await admins.ListAsync(Ct);
        long adminId = postgres.AdminId;
        ListedPerson adminPerson = people.Single(person => person.Id == adminId);
        ListedPerson omarPerson = people.Single(person => person.Email == email);
        Assert.True(adminPerson.IsWorkspaceAdmin);
        Assert.False(omarPerson.IsWorkspaceAdmin);
        long omarId = omarPerson.Id;

        RefusedException self = await Assert.ThrowsAsync<RefusedException>(() => admins.DeactivateAsync(adminId, Ct));
        RefusedException member = await Assert.ThrowsAsync<RefusedException>(() => server.Api<IPersonService>(omar).DeactivateAsync(adminId, Ct));
        RefusedException unknown = await Assert.ThrowsAsync<RefusedException>(() => admins.DeactivateAsync(TestWorkspace.UNKNOWN_ID, Ct));

        Assert.Equal(Refusal.CannotDeactivateYourself, self.Reason);
        Assert.Equal(Refusal.NotWorkspaceAdmin, member.Reason);
        Assert.Equal(Refusal.UnknownPerson, unknown.Reason);
        IReadOnlyList<ListedPerson> after = await admins.ListAsync(Ct);
        Assert.False(after.Single(person => person.Id == adminId).IsDeactivated);
        Assert.False(after.Single(person => person.Id == omarId).IsDeactivated);
    }

    [Fact]
    public async Task Deactivating_a_person_shows_in_the_list_of_people()
    {
        await using HasanaSession server = postgres.SharedSession();
        CookieContainer admin = postgres.NewAdminBrowser();
        (string email, _) = await AddOmarAsync(server, admin);

        await DeactivateAsync(server.Api<IPersonService>(admin), email);

        IReadOnlyList<ListedPerson> people = await server.Api<IPersonService>(admin).ListAsync(Ct);
        Assert.False(people.Single(person => person.Id == postgres.AdminId).IsDeactivated);
        ListedPerson omar = people.Single(person => person.Email == email);
        Assert.Equal(("Omar Haddad", true), (omar.Name, omar.IsDeactivated));
    }

    [Fact]
    public async Task A_provider_session_trades_its_refresh_token_at_every_re_check_and_goes_on()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        CookieContainer sara = await SignedInThroughProviderAsync(server);
        ISignInService signIn = server.Api<ISignInService>(sara);

        server.Clock.Advance(RECHECK - TimeSpan.FromSeconds(1));
        Assert.NotNull((await signIn.GetStateAsync(Ct)).Person);
        Assert.Equal(0, server.Provider.RefreshCount);

        server.Clock.Advance(TimeSpan.FromSeconds(1));
        Assert.NotNull((await signIn.GetStateAsync(Ct)).Person);
        Assert.Equal(1, server.Provider.RefreshCount);

        server.Clock.Advance(RECHECK);
        Assert.NotNull((await signIn.GetStateAsync(Ct)).Person);
        Assert.Equal(2, server.Provider.RefreshCount);
    }

    [Fact]
    public async Task Two_calls_of_one_provider_session_past_its_re_check_both_go_on_though_the_provider_refuses_a_reused_refresh_token()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        CookieContainer sara = await SignedInThroughProviderAsync(server);
        CookieContainer saraAgain = new();
        saraAgain.Add(sara.GetAllCookies());
        server.Clock.Advance(RECHECK);

        SignInState[] states = await Task.WhenAll(
            server.Api<ISignInService>(sara).GetStateAsync(Ct),
            server.Api<ISignInService>(saraAgain).GetStateAsync(Ct));

        Assert.All(states, state => Assert.NotNull(state.Person));
        Assert.Equal(1, server.Provider.RefreshCount);
        server.Clock.Advance(RECHECK);
        Assert.NotNull((await server.Api<ISignInService>(sara).GetStateAsync(Ct)).Person);
        Assert.NotNull((await server.Api<ISignInService>(saraAgain).GetStateAsync(Ct)).Person);
    }

    [Fact]
    public async Task A_provider_session_ends_at_the_re_check_after_the_provider_stops_honouring_it()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        CookieContainer sara = await SignedInThroughProviderAsync(server);
        ISignInService signIn = server.Api<ISignInService>(sara);
        server.Provider.Revoke(SARA.Subject);

        server.Clock.Advance(RECHECK - TimeSpan.FromSeconds(1));
        Assert.NotNull((await signIn.GetStateAsync(Ct)).Person);

        server.Clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Null((await signIn.GetStateAsync(Ct)).Person);
    }

    [Fact]
    public async Task A_provider_session_ends_at_the_re_check_when_the_provider_cannot_be_reached()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        CookieContainer sara = await SignedInThroughProviderAsync(server);
        server.Provider.IsDown = true;

        server.Clock.Advance(RECHECK);

        Assert.Null((await server.Api<ISignInService>(sara).GetStateAsync(Ct)).Person);
    }

    [Fact]
    public async Task A_provider_session_ends_at_the_re_check_after_another_provider_is_connected_which_is_sent_nothing()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        CookieContainer admin = await SignInProviderTests.SetUpAsync(server);
        CookieContainer sara = await SignedInThroughProviderAsync(server, admin);
        await ProviderRefreshTokenTests.ReplaceWithGoogleAsync(server, admin);

        await AssertEndsAskingNobodyAsync(server, sara);
    }

    [Fact]
    public async Task A_provider_session_trades_its_refresh_token_and_goes_on_after_the_same_provider_is_connected_again()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        CookieContainer admin = await SignInProviderTests.SetUpAsync(server);
        CookieContainer sara = await SignedInThroughProviderAsync(server, admin);
        await SignInProviderTests.ConnectAsync(server, admin);

        server.Clock.Advance(RECHECK);

        Assert.NotNull((await server.Api<ISignInService>(sara).GetStateAsync(Ct)).Person);
        Assert.Equal(1, server.Provider.RefreshCount);
    }

    [Fact]
    public async Task A_provider_session_whose_refresh_token_was_just_traded_ends_too_once_another_provider_is_connected()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        CookieContainer admin = await SignInProviderTests.SetUpAsync(server);
        CookieContainer sara = await SignedInThroughProviderAsync(server, admin);
        CookieContainer saraAgain = new();
        saraAgain.Add(sara.GetAllCookies());
        server.Clock.Advance(RECHECK);
        Assert.NotNull((await server.Api<ISignInService>(sara).GetStateAsync(Ct)).Person);

        await ProviderRefreshTokenTests.ReplaceWithGoogleAsync(server, admin);

        Assert.Null((await server.Api<ISignInService>(saraAgain).GetStateAsync(Ct)).Person);
        Assert.Equal(1, server.Provider.RefreshCount);
    }

    [Fact]
    public async Task A_provider_session_with_no_record_of_who_gave_its_refresh_token_ends_at_its_re_check_and_sends_nothing()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        CookieContainer sara = await SignedInThroughProviderAsync(server);
        Forget("hasana.provider-issuer", (server, sara));

        await AssertEndsAskingNobodyAsync(server, sara);
    }

    [Fact]
    public async Task A_provider_without_refresh_tokens_leaves_the_re_check_to_the_account_state()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        server.Provider.HasRefreshTokens = false;
        CookieContainer sara = await SignedInThroughProviderAsync(server);
        ISignInService signIn = server.Api<ISignInService>(sara);
        server.Provider.IsDown = true;

        server.Clock.Advance(RECHECK);

        Assert.NotNull((await signIn.GetStateAsync(Ct)).Person);
        Assert.Equal(0, server.Provider.RefreshCount);
    }

    [Fact]
    public async Task Turning_password_sign_in_off_ends_password_sessions_at_their_re_check_and_leaves_provider_sessions_without_refresh_tokens()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        server.Provider.HasRefreshTokens = false;
        CookieContainer admin = await SignInProviderTests.SetUpAsync(server);
        await SignInProviderTests.ConnectAsync(server, admin);
        (_, CookieContainer omar) = await AddOmarAsync(server, admin);
        CookieContainer sara = new();
        await server.SignInThroughProviderAsync(sara, SARA);
        ISignInService omarsSignIn = server.Api<ISignInService>(omar);

        server.Clock.Advance(RECHECK);
        Assert.NotNull((await omarsSignIn.GetStateAsync(Ct)).Person);
        await SignInProviderTests.TurnPasswordSignInOffAsync(server, admin);
        server.Clock.Advance(RECHECK - TimeSpan.FromSeconds(1));
        Assert.NotNull((await omarsSignIn.GetStateAsync(Ct)).Person);

        server.Clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Null((await omarsSignIn.GetStateAsync(Ct)).Person);
        Assert.NotNull((await server.Api<ISignInService>(sara).GetStateAsync(Ct)).Person);
        Assert.NotNull((await server.Api<ISignInService>(admin).GetStateAsync(Ct)).Person);
    }

    [Fact]
    public async Task A_session_with_no_record_of_how_it_started_counts_as_a_password_session()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        server.Provider.HasRefreshTokens = false;
        CookieContainer admin = await SignInProviderTests.SetUpAsync(server);
        await SignInProviderTests.ConnectAsync(server, admin);
        CookieContainer sara = new();
        await server.SignInThroughProviderAsync(sara, SARA);
        Forget("hasana.sign-in-method", (server, sara));
        ISignInService signIn = server.Api<ISignInService>(sara);

        server.Clock.Advance(RECHECK);
        Assert.NotNull((await signIn.GetStateAsync(Ct)).Person);

        await SignInProviderTests.TurnPasswordSignInOffAsync(server, admin);
        server.Clock.Advance(RECHECK);
        Assert.Null((await signIn.GetStateAsync(Ct)).Person);
    }

    [Fact]
    public async Task Deactivating_ends_a_provider_session_that_the_provider_still_honours()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        CookieContainer admin = await SignInProviderTests.SetUpAsync(server);
        await SignInProviderTests.ConnectAsync(server, admin);
        CookieContainer sara = new();
        await server.SignInThroughProviderAsync(sara, SARA);
        await DeactivateAsync(server.Api<IPersonService>(admin), SARA.Email);

        server.Clock.Advance(RECHECK);

        Assert.Null((await server.Api<ISignInService>(sara).GetStateAsync(Ct)).Person);
    }

    [Fact]
    public async Task A_deactivated_person_cannot_sign_in_through_the_provider_at_once()
    {
        await using HasanaSession server = HasanaServer.Start(postgres);
        CookieContainer admin = await SignInProviderTests.SetUpAsync(server);
        await SignInProviderTests.ConnectAsync(server, admin);
        await server.SignInThroughProviderAsync(new CookieContainer(), SARA);
        await DeactivateAsync(server.Api<IPersonService>(admin), SARA.Email);
        CookieContainer browser = new();
        ISignInService signIn = server.Api<ISignInService>(browser);
        ProviderSignInFinish answer = server.Provider.SignIn(await HasanaServer.StartProviderSignInAsync(signIn), SARA);

        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(() => signIn.FinishProviderSignInAsync(answer, Ct));

        Assert.Equal(Refusal.PersonDeactivated, refusal.Reason);
        Assert.Null((await signIn.GetStateAsync(Ct)).Person);
    }

    [Fact]
    public async Task A_deactivated_person_cannot_use_an_invite_they_had_not_yet_accepted()
    {
        await using HasanaSession server = postgres.SharedSession();
        CookieContainer admin = postgres.NewAdminBrowser();
        string email = $"recheck.{postgres.NextUniqueId()}@alnoor.example";
        SentInvite sent = await server.Api<IInviteService>(admin).InviteAsync(InviteTests.Form(form => form.Email = email), Ct);
        await DeactivateAsync(server.Api<IPersonService>(admin), email);

        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(() =>
            server.Api<IInviteService>(new CookieContainer()).AcceptAsync(InviteTests.Accept(sent.Token), Ct));

        Assert.Equal(Refusal.InvalidInviteLink, refusal.Reason);
    }

    /// <summary>Fails unless the session in <paramref name="browser" /> ends at its next re-check with nothing sent to the provider.</summary>
    private static async Task AssertEndsAskingNobodyAsync(HasanaSession server, CookieContainer browser)
    {
        int requestCount = server.Provider.RequestCount;

        server.Clock.Advance(RECHECK);

        Assert.Null((await server.Api<ISignInService>(browser).GetStateAsync(Ct)).Person);
        Assert.Equal(requestCount, server.Provider.RequestCount);
    }

    /// <summary>Invites Omar through the workspace admin in <paramref name="admin" /> and signs him in; his email and browser.</summary>
    private async Task<(string Email, CookieContainer Browser)> AddOmarAsync(HasanaSession server, CookieContainer admin)
    {
        string email = $"recheck.{postgres.NextUniqueId()}@alnoor.example";
        SentInvite sent = await server.Api<IInviteService>(admin).InviteAsync(InviteTests.Form(form => form.Email = email), Ct);
        CookieContainer omar = new();
        await server.Api<IInviteService>(omar).AcceptAsync(InviteTests.Accept(sent.Token), Ct);
        return (email, omar);
    }

    internal static async Task DeactivateAsync(IPersonService people, string email)
    {
        long id = (await people.ListAsync(Ct)).Single(person => person.Email == email).Id;
        await people.DeactivateAsync(id, Ct);
    }

    private static async Task<CookieContainer> SignedInThroughProviderAsync(HasanaSession server) =>
        await SignedInThroughProviderAsync(server, await SignInProviderTests.SetUpAsync(server));

    /// <summary>Connects the provider as the workspace admin in <paramref name="admin" /> and signs Sara in through it in a new browser; that browser.</summary>
    private static async Task<CookieContainer> SignedInThroughProviderAsync(HasanaSession server, CookieContainer admin)
    {
        await SignInProviderTests.ConnectAsync(server, admin);
        CookieContainer sara = new();
        Assert.Equal("Sara Al-Qahtani", (await server.SignInThroughProviderAsync(sara, SARA))?.Name);
        return sara;
    }

    /// <summary>Seals the session cookie of <paramref name="session" /> again without its <paramref name="item" />.</summary>
    internal static void Forget(string item, (HasanaSession Server, CookieContainer Browser) session)
    {
        ISecureDataFormat<AuthenticationTicket> format = session.Server.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get(CookieAuthenticationDefaults.AuthenticationScheme).TicketDataFormat;
        Cookie cookie = session.Browser.GetAllCookies().Single(candidate => candidate.Name == "hasana.session");
        AuthenticationTicket ticket = format.Unprotect(cookie.Value)!;
        Assert.True(ticket.Properties.Items.Remove(item));
        cookie.Value = format.Protect(ticket);
    }

    /// <summary>Whether the answer to a request for <paramref name="address" /> tells <paramref name="browser" /> that its account is deactivated.</summary>
    private static async Task<bool> IsToldAsync(HttpClient browser, string address)
    {
        using HttpResponseMessage answer = address == "/" ? await browser.GetAsync(address, Ct) : await browser.PostAsJsonAsync(address, Array.Empty<object>(), Ct);
        return answer.Headers.Contains(SessionRecheck.DEACTIVATED_HEADER);
    }

    private static PasswordSignIn PasswordFor(string email) => new() { Email = email, Password = InviteTests.INVITED_PASSWORD };
}
