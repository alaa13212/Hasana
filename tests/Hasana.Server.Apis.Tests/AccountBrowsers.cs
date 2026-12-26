using System.Net;
using Hasana.Application.AuthenticatorCodes;
using Hasana.Application.SignIn;
using Hasana.Domain.AuthenticatorCodes;
using Hasana.Domain.Extensions;
using Hasana.Domain.People;
using Hasana.Domain.SignIn;
using Hasana.Infrastructure.Database;

namespace Hasana.Server.Apis.Tests;

/// <summary>The browsers <paramref name="person" /> signs in to in each way, and the authenticator code they add and remove there.</summary>
internal sealed class AccountBrowsers(TestWorkspace workspace, TestWorkspace.Member person)
{
    /// <summary>How long an authenticator app takes to show a code not used yet.</summary>
    private static readonly TimeSpan NEXT_CODE = TimeSpan.FromSeconds(31);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private HasanaSession Server => workspace.Server;

    /// <summary>The secret of the authenticator code last added with <see cref="AddCodeAsync" /> and not removed since; null when there is none.</summary>
    private string? Secret { get; set; }

    /// <summary>A browser signed in with the password and, when one was added, an authenticator code, after which the app shows the next one.</summary>
    public async Task<CookieContainer> SignInAsync()
    {
        CookieContainer browser = new();
        string code = Secret is { } secret ? CodeOf(secret) : string.Empty;
        await Server.Api<ISignInService>(browser).SignInAsync(new PasswordSignIn { Email = person.Email, Password = SetupTests.PASSWORD, Code = code }, Ct);
        if (Secret is not null)
            Server.Clock.Advance(NEXT_CODE);

        return browser;
    }

    /// <summary>A browser signed in with an admin sign-in link printed for the person.</summary>
    public async Task<CookieContainer> SignInWithLinkAsync()
    {
        SecretToken token = SecretToken.Create();
        await using HasanaDbContext db = workspace.OpenDatabase();
        db.AdminSignInLinks.Add(new AdminSignInLink { PersonId = person.Id, TokenHash = TokenHashes.Of(token.Value), ExpiresAt = Server.Clock.GetUtcNow() + TimeSpan.FromMinutes(30) });
        await db.SaveChangesAsync(Ct);
        CookieContainer browser = new();
        await Server.Api<ISignInService>(browser).SignInWithAdminSignInLinkAsync(new OpenedAdminSignInLink { Token = token.Value }, Ct);
        return browser;
    }

    public async Task<CookieContainer> SignInThroughProviderAsync(params string[]? groups)
    {
        CookieContainer browser = new();
        Assert.Equal(person.Id, (await Server.SignInThroughProviderAsync(browser, new ProviderAccount($"{person.Id}-at-provider", person.Email, Groups: groups)))?.Id);
        return browser;
    }

    /// <summary>The session of <paramref name="browser" /> adds an authenticator code whose app shows the right code, with the current password.</summary>
    public async Task AddCodeAsync(CookieContainer browser)
    {
        IAuthenticatorCodeService codes = Server.Api<IAuthenticatorCodeService>(browser);
        string secret = (await codes.StartSetupAsync(Ct)).Secret;
        await codes.AddAsync(new AddAuthenticatorCodeForm { Secret = secret, Password = SetupTests.PASSWORD, Code = CodeOf(secret) }, Ct);
        Secret = secret;
    }

    /// <summary>As <see cref="AddCodeAsync" />, until the app shows the next code.</summary>
    public async Task AddCodeAndWaitAsync(CookieContainer browser)
    {
        await AddCodeAsync(browser);
        Server.Clock.Advance(NEXT_CODE);
    }

    /// <summary>The session of <paramref name="browser" /> removes the authenticator code with the one the app shows <paramref name="stepsAhead" /> steps from now.</summary>
    public async Task RemoveCodeAsync(CookieContainer browser, int stepsAhead = 0)
    {
        await Server.Api<IAuthenticatorCodeService>(browser).RemoveAsync(new RemoveAuthenticatorCodeForm { Code = CodeOf(Secret!, stepsAhead) }, Ct);
        Secret = null;
    }

    public async Task<bool> IsLiveAsync(CookieContainer browser) => (await Server.Api<ISignInService>(browser).GetStateAsync(Ct)).Person is not null;

    public async Task<bool[]> AreLiveAsync(params CookieContainer[] browsers) => await Task.WhenAll(browsers.Select(IsLiveAsync));

    private string CodeOf(string secret, int stepsAhead = 0) => new AuthenticatorSecret(secret).CodeAt(AuthenticatorSecret.StepAt(Server.Clock.GetUtcNow()) + stepsAhead);
}
