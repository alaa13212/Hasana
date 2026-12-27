using System.Net;
using Hasana.Application.Push;
using Hasana.Application.SignIn;
using Hasana.Infrastructure.Agents;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

public sealed class SecureCookieTests(PostgresContainer postgres)
{
    private const string BROWSER_COOKIE = "hasana.browser";
    private const string PROVIDER_COOKIE = "hasana.provider-sign-in";
    private const string SESSION_COOKIE = "hasana.session";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(ConfiguredAddress.PUBLIC_URL_KEY)]
    [InlineData(ConfiguredAddress.EMAIL_PUBLIC_URL_KEY)]
    public async Task Behind_a_proxy_that_ends_TLS_every_cookie_is_Secure_once_the_address_set_is_https(string setting)
    {
        await using TestWorkspace workspace = await StartAsync(setting, "https://hasana.alnoor.example");
        CookieContainer browser = await StartProviderSignInAsync(workspace);
        using FakePushDevice phone = new();
        await workspace.Server.Api<IPushDeviceService>(browser).TurnOnAsync(phone.Form, Ct);

        Assert.Equal([(BROWSER_COOKIE, true), (PROVIDER_COOKIE, true), (SESSION_COOKIE, true)], CookiesOf(browser));
    }

    [Theory]
    [InlineData("")]
    [InlineData("http://localhost:8080")]
    public async Task On_plain_http_without_an_https_address_set_the_cookies_are_not_Secure_and_the_session_goes_on(string address)
    {
        await using TestWorkspace workspace = await StartAsync(ConfiguredAddress.PUBLIC_URL_KEY, address);
        CookieContainer browser = await StartProviderSignInAsync(workspace);

        Assert.Equal([(PROVIDER_COOKIE, false), (SESSION_COOKIE, false)], CookiesOf(browser));
        Assert.NotNull((await workspace.Server.Api<ISignInService>(browser).GetStateAsync(Ct)).Person);
    }

    [Fact]
    public async Task A_request_that_arrives_over_https_gets_Secure_cookies_without_an_address_set()
    {
        await using TestWorkspace workspace = await StartAsync(ConfiguredAddress.PUBLIC_URL_KEY, string.Empty);
        await SignInProviderTests.ConnectAsync(workspace.Server, workspace.Admin.Browser);
        CookieContainer browser = new();
        HttpClient client = workspace.Server.CreateDefaultClient(new FailureDetailHandler(), new CookieContainerHandler(browser));
        client.BaseAddress = new Uri("https://localhost/");
        using IServiceScope scope = TestApiClientFactory.CreateScope(client);
        ISignInService signIn = scope.ServiceProvider.GetRequiredService<ISignInService>();
        await signIn.SignInAsync(new PasswordSignIn { Email = SetupTests.ADMIN_EMAIL, Password = SetupTests.PASSWORD }, Ct);
        await HasanaServer.StartProviderSignInAsync(signIn);

        Assert.Equal([(PROVIDER_COOKIE, true), (SESSION_COOKIE, true)], CookiesOf(browser));
    }

    private Task<TestWorkspace> StartAsync(string setting, string address) => (setting, address) switch
    {
        (ConfiguredAddress.PUBLIC_URL_KEY, "") => TestWorkspace.StartAloneAsync(postgres),
        (ConfiguredAddress.PUBLIC_URL_KEY, "https://hasana.alnoor.example") => TestWorkspace.StartAloneAsync(postgres, ServerKind.WebOnHttps),
        _ => TestWorkspace.StartAloneAsync(postgres, builder =>
        {
            HasanaServer.WebOnly(builder);
            builder.UseSetting(setting, address);
        }),
    };

    /// <summary>Connects the provider and starts a sign-in through it in a browser signed in as the workspace admin.</summary>
    private static async Task<CookieContainer> StartProviderSignInAsync(TestWorkspace workspace)
    {
        await SignInProviderTests.ConnectAsync(workspace.Server, workspace.Admin.Browser);
        CookieContainer browser = new();
        ISignInService signIn = workspace.Server.Api<ISignInService>(browser);
        await signIn.SignInAsync(new PasswordSignIn { Email = SetupTests.ADMIN_EMAIL, Password = SetupTests.PASSWORD }, Ct);
        await HasanaServer.StartProviderSignInAsync(signIn);
        return browser;
    }

    /// <summary>The name of each cookie <paramref name="browser" /> holds and whether it is Secure.</summary>
    private static IEnumerable<(string Name, bool IsSecure)> CookiesOf(CookieContainer browser) =>
        browser.GetAllCookies().Select(cookie => (cookie.Name, cookie.Secure)).Order();
}
