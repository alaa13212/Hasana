using System.Net;
using Hasana.Application.AuthenticatorCodes;
using Hasana.Application.PasswordResets;
using Hasana.Application.People;
using Hasana.Application.Settings;
using Hasana.Domain.AuthenticatorCodes;

namespace Hasana.Server.Apis.Tests;

/// <summary>An install of its own where Huda is the only workspace admin and Omar signs in with a password.</summary>
public abstract class OmarAccessTestsBase(PostgresContainer postgres) : IAsyncLifetime
{
    protected const string NEW_PASSWORD = "a brand new passphrase";

    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>What the install's server runs.</summary>
    private protected virtual ServerKind Kind => ServerKind.Web;

    private protected TestWorkspace Workspace { get; private set; } = null!;

    private protected TestWorkspace.Member Omar { get; private set; } = null!;

    private protected HasanaSession Server => Workspace.Server;

    private protected TestWorkspace.Member Huda => Workspace.Admin;

    public async ValueTask InitializeAsync()
    {
        Workspace = await TestWorkspace.StartAloneAsync(postgres, Kind);
        Omar = await Workspace.AddPersonAsync("Omar Salem");
    }

    public async ValueTask DisposeAsync()
    {
        await Workspace.DisposeAsync();
        GC.SuppressFinalize(this);
    }

    private protected IPersonService PeopleAs(TestWorkspace.Member member) => Server.Api<IPersonService>(member.Browser);

    protected IAuthenticatorCodeService CodesIn(CookieContainer browser) => Server.Api<IAuthenticatorCodeService>(browser);

    protected Task<IReadOnlyList<SettingChange>> ChangesAsync() => Server.Api<IOrganisationSettingsService>(Huda.Browser).GetChangesAsync(Ct);

    private protected Task<CopiedPasswordResetLink> CopyAsync(TestWorkspace.Member admin, long personId) => Server.Api<IPasswordResetService>(admin.Browser).CopyLinkAsync(personId, Ct);

    protected Task ResetAsync(string token) =>
        Server.Api<IPasswordResetService>(new CookieContainer()).ResetAsync(new PasswordResetForm { Token = token, Password = NEW_PASSWORD }, Ct);

    /// <summary>Adds an authenticator code to the person signed in to <paramref name="browser" />; its secret.</summary>
    protected async Task<AuthenticatorSecret> AddCodeAsync(CookieContainer browser)
    {
        AuthenticatorSetup setup = await CodesIn(browser).StartSetupAsync(Ct);
        AuthenticatorSecret secret = new(setup.Secret);
        string code = secret.CodeAt(AuthenticatorSecret.StepAt(Server.Clock.GetUtcNow()));
        await CodesIn(browser).AddAsync(new AddAuthenticatorCodeForm { Secret = setup.Secret, Password = SetupTests.PASSWORD, Code = code }, Ct);
        return secret;
    }
}
