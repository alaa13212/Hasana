using System.Net;
using Hasana.Application.Refusals;
using Hasana.Application.Setup;
using Hasana.Application.SignIn;

namespace Hasana.Server.Apis.Tests;

public sealed class SignInTests(PostgresContainer postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_workspace_admin_signs_in_with_their_password_and_out_again()
    {
        await using HasanaServer server = await SetUpAsync();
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
        await using HasanaServer server = await SetUpAsync();
        ISignInService signIn = server.Api<ISignInService>(new CookieContainer());

        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(() => signIn.SignInAsync(new PasswordSignIn { Email = email, Password = password }, Ct));

        Assert.Equal(Refusal.WrongEmailOrPassword, refusal.Reason);
        Assert.Null((await signIn.GetStateAsync(Ct)).Person);
    }

    [Fact]
    public async Task Signing_out_without_a_session_does_nothing()
    {
        await using HasanaServer server = await SetUpAsync();
        ISignInService signIn = server.Api<ISignInService>(new CookieContainer());

        await signIn.SignOutAsync(Ct);

        Assert.Null((await signIn.GetStateAsync(Ct)).Person);
    }

    [Fact]
    public async Task A_session_ends_30_days_after_its_last_use()
    {
        await using HasanaServer server = await SetUpAsync();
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
        await using HasanaServer server = await SetUpAsync();
        ISignInService signIn = await SignedInAsync(server, new CookieContainer());

        server.Clock.Advance(TimeSpan.FromDays(30) + TimeSpan.FromSeconds(1));

        Assert.Null((await signIn.GetStateAsync(Ct)).Person);
    }

    [Fact]
    public async Task A_session_started_on_one_web_container_works_on_another()
    {
        string database = await postgres.CreateDatabaseAsync();
        CookieContainer browser = new();
        await using HasanaServer first = new(database);
        await first.Api<ISetupService>(browser).SetUpAsync(SetupTests.Form(), Ct);

        await using HasanaServer second = new(database);

        Assert.Equal("Huda Al-Harbi", (await second.Api<ISignInService>(browser).GetStateAsync(Ct)).Person?.Name);
    }

    /// <summary>A server whose install the first workspace admin has set up, in a browser other than the tests'.</summary>
    private async Task<HasanaServer> SetUpAsync()
    {
        HasanaServer server = await HasanaServer.StartAsync(postgres);
        await server.Api<ISetupService>().SetUpAsync(SetupTests.Form(), Ct);
        return server;
    }

    /// <summary>The sign-in service of a browser holding <paramref name="cookies" />, signed in as the workspace admin.</summary>
    private static async Task<ISignInService> SignedInAsync(HasanaServer server, CookieContainer cookies)
    {
        ISignInService signIn = server.Api<ISignInService>(cookies);
        await signIn.SignInAsync(new PasswordSignIn { Email = SetupTests.ADMIN_EMAIL, Password = SetupTests.PASSWORD }, Ct);
        return signIn;
    }
}
