using System.Net;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;

namespace Hasana.Server.Apis.Tests;

public sealed class SignInTests(PostgresContainer postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_workspace_admin_signs_in_with_their_password_and_out_again()
    {
        await using HasanaSession server = postgres.SharedSession();
        CookieContainer browser = new();
        ISignInService signIn = server.Api<ISignInService>(browser);

        await signIn.SignInAsync(new PasswordSignIn { Email = "  huda@alnoor.EXAMPLE ", Password = SetupTests.PASSWORD }, Ct);
        Assert.Equal("Huda Al-Harbi", (await signIn.GetStateAsync(Ct)).Person?.Name);

        await signIn.SignOutAsync(Ct);
        SignInState state = await signIn.GetStateAsync(Ct);
        Assert.True(state.IsSetUp);
        Assert.Null(state.Person);
    }

    [Theory]
    [InlineData(SetupTests.ADMIN_EMAIL, "not the right password")]
    [InlineData("nobody@alnoor.example", SetupTests.PASSWORD)]
    public async Task A_wrong_email_or_password_is_refused_without_saying_which(string email, string password)
    {
        await using HasanaSession server = postgres.SharedSession();
        ISignInService signIn = server.Api<ISignInService>(new CookieContainer());

        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(() => signIn.SignInAsync(new PasswordSignIn { Email = email, Password = password }, Ct));

        Assert.Equal(Refusal.WrongEmailOrPassword, refusal.Reason);
        Assert.Null((await signIn.GetStateAsync(Ct)).Person);
    }

    [Theory]
    [InlineData(" ", SetupTests.PASSWORD, Refusal.MissingEmail)]
    [InlineData(SetupTests.ADMIN_EMAIL, "", Refusal.MissingPassword)]
    public async Task An_empty_email_or_password_is_refused_as_missing(string email, string password, Refusal expected)
    {
        await using HasanaSession server = postgres.SharedSession();

        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(() => server.Api<ISignInService>(new CookieContainer()).SignInAsync(new PasswordSignIn { Email = email, Password = password }, Ct));

        Assert.Equal(expected, refusal.Reason);
    }

    [Fact]
    public async Task Signing_out_without_a_session_does_nothing()
    {
        await using HasanaSession server = postgres.SharedSession();
        ISignInService signIn = server.Api<ISignInService>(new CookieContainer());

        await signIn.SignOutAsync(Ct);

        Assert.Null((await signIn.GetStateAsync(Ct)).Person);
    }

    [Theory]
    [InlineData(-10)]
    [InlineData(10)]
    public async Task A_session_goes_by_the_tests_clock_however_far_that_is_from_the_real_one(int years)
    {
        await using HasanaSession server = postgres.SharedSession(TimeProvider.System.GetUtcNow().AddYears(years));
        CookieContainer browser = new();
        ISignInService signIn = await SignedInAsync(server, browser);

        Assert.NotNull((await signIn.GetStateAsync(Ct)).Person);

        await signIn.SignOutAsync(Ct);
        Assert.Empty(browser.GetAllCookies());
    }

    [Fact]
    public async Task A_session_ends_30_days_after_its_last_use()
    {
        await using HasanaSession server = postgres.SharedSession();
        ISignInService signIn = await SignedInAsync(server, new CookieContainer());

        server.Clock.Advance(TimeSpan.FromDays(10));
        Assert.NotNull((await signIn.GetStateAsync(Ct)).Person);
        server.Clock.Advance(TimeSpan.FromDays(30) - TimeSpan.FromMinutes(1));
        Assert.NotNull((await signIn.GetStateAsync(Ct)).Person);

        server.Clock.Advance(TimeSpan.FromDays(30) + TimeSpan.FromMinutes(1));
        Assert.Null((await signIn.GetStateAsync(Ct)).Person);
    }

    [Fact]
    public async Task A_session_unused_for_30_days_has_ended()
    {
        await using HasanaSession server = postgres.SharedSession();
        ISignInService signIn = await SignedInAsync(server, new CookieContainer());

        server.Clock.Advance(TimeSpan.FromDays(30) + TimeSpan.FromSeconds(1));

        Assert.Null((await signIn.GetStateAsync(Ct)).Person);
    }

    [Fact]
    public async Task A_session_started_on_one_web_container_works_on_another()
    {
        await using HasanaSession first = postgres.SharedSession();
        CookieContainer browser = new();
        await SignedInAsync(first, browser);

        await using HasanaSession second = first.On(new HasanaServer(postgres.SharedDatabase, HasanaServer.WebOnly));

        Assert.Equal("Huda Al-Harbi", (await second.Api<ISignInService>(browser).GetStateAsync(Ct)).Person?.Name);
    }

    /// <summary>The sign-in service of a browser holding <paramref name="cookies" />, signed in as the workspace admin.</summary>
    private static async Task<ISignInService> SignedInAsync(HasanaSession server, CookieContainer cookies)
    {
        ISignInService signIn = server.Api<ISignInService>(cookies);
        await signIn.SignInAsync(new PasswordSignIn { Email = SetupTests.ADMIN_EMAIL, Password = SetupTests.PASSWORD }, Ct);
        return signIn;
    }
}
