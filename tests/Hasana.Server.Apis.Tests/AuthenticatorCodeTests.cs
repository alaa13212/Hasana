using System.Net;
using Hasana.Application.AuthenticatorCodes;
using Hasana.Application.Invites;
using Hasana.Application.PasswordResets;
using Hasana.Application.Refusals;
using Hasana.Application.Settings;
using Hasana.Application.Setup;
using Hasana.Application.SignIn;
using Hasana.Domain.AuthenticatorCodes;
using Hasana.Infrastructure.Database;
using Hasana.RemoteService;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

public sealed class AuthenticatorCodeTests(PostgresContainer postgres)
{
    private const string OMAR_EMAIL = InviteTests.INVITED_EMAIL;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Setup_offers_a_secret_and_an_address_an_authenticator_app_opens()
    {
        await using Install install = await InstallAsync();

        AuthenticatorSetup setup = await install.OmarCodes.StartSetupAsync(Ct);

        Assert.True(AuthenticatorSecret.IsValid(setup.Secret));
        Assert.StartsWith("otpauth://totp/Al-Noor%20Studio:omar%40alnoor.example?", setup.Address, StringComparison.Ordinal);
        Assert.Contains($"secret={setup.Secret}", setup.Address, StringComparison.Ordinal);
        Assert.Contains("issuer=Al-Noor%20Studio", setup.Address, StringComparison.Ordinal);
        Assert.NotEqual(setup.Secret, (await install.OmarCodes.StartSetupAsync(Ct)).Secret);
    }

    [Fact]
    public async Task A_member_adds_an_authenticator_code_and_sign_in_then_asks_for_it()
    {
        await using Install install = await InstallAsync();

        string secret = await install.OmarAddsACodeAsync();

        Assert.True((await install.OmarCodes.GetStatusAsync(Ct)).HasCode);
        ISignInService signIn = install.Server.Api<ISignInService>(new CookieContainer());
        await AssertRefusedAsync(Refusal.AuthenticatorCodeRequired, () => signIn.SignInAsync(OmarSignIn(), Ct));
        await AssertRefusedAsync(Refusal.WrongAuthenticatorCode, () => signIn.SignInAsync(OmarSignIn(install.WrongCode(secret)), Ct));
        Assert.Null((await signIn.GetStateAsync(Ct)).Person);
        await signIn.SignInAsync(OmarSignIn(install.CodeFor(secret)), Ct);
        Assert.Equal("Omar Haddad", (await signIn.GetStateAsync(Ct)).Person?.Name);
    }

    [Fact]
    public async Task A_wrong_password_is_refused_the_same_way_whether_or_not_the_account_has_a_code()
    {
        await using Install install = await InstallAsync();
        string secret = await install.OmarAddsACodeAsync();
        ISignInService signIn = install.Server.Api<ISignInService>(new CookieContainer());

        PasswordSignIn wrongPassword = OmarSignIn(install.CodeFor(secret)) with { Password = "not the right password" };

        await AssertRefusedAsync(Refusal.WrongEmailOrPassword, () => signIn.SignInAsync(wrongPassword, Ct));
    }

    [Fact]
    public async Task A_code_that_does_not_match_adds_nothing()
    {
        await using Install install = await InstallAsync();
        AuthenticatorSetup setup = await install.OmarCodes.StartSetupAsync(Ct);

        await AssertRefusedAsync(Refusal.WrongAuthenticatorCode,
            () => install.OmarCodes.AddAsync(new AddAuthenticatorCodeForm { Secret = setup.Secret, Code = install.WrongCode(setup.Secret) }, Ct));

        Assert.False((await install.OmarCodes.GetStatusAsync(Ct)).HasCode);
        await install.Server.Api<ISignInService>(new CookieContainer()).SignInAsync(OmarSignIn(), Ct);
    }

    [Fact]
    public async Task A_secret_that_is_not_one_Hasana_would_offer_adds_nothing()
    {
        await using Install install = await InstallAsync();

        await AssertRefusedAsync(Refusal.WrongAuthenticatorCode,
            () => install.OmarCodes.AddAsync(new AddAuthenticatorCodeForm { Secret = "AAAA", Code = "000000" }, Ct));

        Assert.False((await install.OmarCodes.GetStatusAsync(Ct)).HasCode);
    }

    [Fact]
    public async Task A_member_with_a_code_cannot_add_another_until_they_remove_it()
    {
        await using Install install = await InstallAsync();
        await install.OmarAddsACodeAsync();
        AuthenticatorSetup setup = await install.OmarCodes.StartSetupAsync(Ct);

        await AssertRefusedAsync(Refusal.AuthenticatorCodeAlreadySet,
            () => install.OmarCodes.AddAsync(new AddAuthenticatorCodeForm { Secret = setup.Secret, Code = install.CodeFor(setup.Secret) }, Ct));
    }

    [Fact]
    public async Task A_member_removes_their_code_with_a_current_one_and_signs_in_with_the_password_alone_again()
    {
        await using Install install = await InstallAsync();
        string secret = await install.OmarAddsACodeAsync();

        await AssertRefusedAsync(Refusal.WrongAuthenticatorCode,
            () => install.OmarCodes.RemoveAsync(new RemoveAuthenticatorCodeForm { Code = install.WrongCode(secret) }, Ct));
        Assert.True((await install.OmarCodes.GetStatusAsync(Ct)).HasCode);
        await install.OmarCodes.RemoveAsync(new RemoveAuthenticatorCodeForm { Code = install.CodeFor(secret) }, Ct);

        Assert.False((await install.OmarCodes.GetStatusAsync(Ct)).HasCode);
        ISignInService signIn = install.Server.Api<ISignInService>(new CookieContainer());
        await signIn.SignInAsync(OmarSignIn(), Ct);
        Assert.Equal("Omar Haddad", (await signIn.GetStateAsync(Ct)).Person?.Name);
    }

    [Fact]
    public async Task A_member_without_a_code_has_none_to_remove()
    {
        await using Install install = await InstallAsync();

        await AssertRefusedAsync(Refusal.AuthenticatorCodeNotSet,
            () => install.OmarCodes.RemoveAsync(new RemoveAuthenticatorCodeForm { Code = "000000" }, Ct));
    }

    [Fact]
    public async Task A_code_works_once_and_the_next_one_works_after_the_step_moves_on()
    {
        await using Install install = await InstallAsync();
        string secret = await install.OmarAddsACodeAsync();
        string used = install.CodeFor(secret);
        await install.Server.Api<ISignInService>(new CookieContainer()).SignInAsync(OmarSignIn(used), Ct);
        ISignInService signIn = install.Server.Api<ISignInService>(new CookieContainer());

        await AssertRefusedAsync(Refusal.WrongAuthenticatorCode, () => signIn.SignInAsync(OmarSignIn(used), Ct));
        install.Server.Clock.Advance(TimeSpan.FromSeconds(31));
        await signIn.SignInAsync(OmarSignIn(install.CodeFor(secret)), Ct);

        Assert.Equal("Omar Haddad", (await signIn.GetStateAsync(Ct)).Person?.Name);
    }

    [Fact]
    public async Task Only_a_password_account_has_an_authenticator_code()
    {
        await using Install install = await InstallAsync();
        await using HasanaDbContext db = TestDatabase.Open(install.Database);
        await db.People.Where(person => person.Email == OMAR_EMAIL).ExecuteUpdateAsync(person => person.SetProperty(omar => omar.PasswordHash, (string?)null), Ct);

        string secret = AuthenticatorSecret.Create().Text;

        Assert.False((await install.OmarCodes.GetStatusAsync(Ct)).HasPasswordAccount);
        await AssertRefusedAsync(Refusal.NoPasswordAccount, () => install.OmarCodes.StartSetupAsync(Ct));
        await AssertRefusedAsync(Refusal.NoPasswordAccount,
            () => install.OmarCodes.AddAsync(new AddAuthenticatorCodeForm { Secret = secret, Code = install.CodeFor(secret) }, Ct));
    }

    [Fact]
    public async Task Without_a_session_nobody_adds_or_removes_a_code()
    {
        await using Install install = await InstallAsync();
        IAuthenticatorCodeService nobody = install.Server.Api<IAuthenticatorCodeService>(new CookieContainer());

        RemoteServiceException refused = await Assert.ThrowsAsync<RemoteServiceException>(() => nobody.StartSetupAsync(Ct));

        Assert.Equal((int)HttpStatusCode.Unauthorized, refused.StatusCode);
    }

    [Fact]
    public async Task A_workspace_admin_requires_codes_and_a_member_without_one_must_add_it_before_continuing()
    {
        await using Install install = await InstallAsync();
        Assert.False((await install.OmarSession.GetStateAsync(Ct)).ShouldAddAuthenticatorCode);

        await install.AdminRequiresCodesAsync();

        Assert.True((await install.OmarSession.GetStateAsync(Ct)).ShouldAddAuthenticatorCode);
        Assert.True((await install.OmarCodes.GetStatusAsync(Ct)).ShouldAddCode);
        RemoteServiceException blocked = await Assert.ThrowsAsync<RemoteServiceException>(() => install.OmarSettings.GetAsync(Ct));
        Assert.Equal((int)HttpStatusCode.Forbidden, blocked.StatusCode);
        await install.OmarAddsACodeAsync();
        Assert.False((await install.OmarSession.GetStateAsync(Ct)).ShouldAddAuthenticatorCode);
        Assert.Equal(6, (await install.OmarSettings.GetAsync(Ct)).MemberCapacity);
    }

    [Fact]
    public async Task The_requirement_holds_a_member_who_signs_in_afterwards_and_the_workspace_admin_too()
    {
        await using Install install = await InstallAsync();
        await install.AdminRequiresCodesAsync();

        ISignInService signIn = install.Server.Api<ISignInService>(new CookieContainer());
        await signIn.SignInAsync(OmarSignIn(), Ct);

        Assert.True((await signIn.GetStateAsync(Ct)).ShouldAddAuthenticatorCode);
        Assert.True((await install.Server.Api<ISignInService>(install.AdminBrowser).GetStateAsync(Ct)).ShouldAddAuthenticatorCode);
    }

    [Fact]
    public async Task A_workspace_admin_who_has_a_code_keeps_working_when_they_require_codes_and_lifts_the_requirement_again()
    {
        await using Install install = await InstallAsync();
        IAuthenticatorCodeService adminCodes = install.Server.Api<IAuthenticatorCodeService>(install.AdminBrowser);
        AuthenticatorSetup setup = await adminCodes.StartSetupAsync(Ct);
        await adminCodes.AddAsync(new AddAuthenticatorCodeForm { Secret = setup.Secret, Code = install.CodeFor(setup.Secret) }, Ct);

        await install.AdminRequiresCodesAsync();
        Assert.True((await install.AdminSettings.GetAsync(Ct)).IsAuthenticatorCodeRequired);
        await install.AdminSettings.ChangeAsync(Form(await install.AdminSettings.GetAsync(Ct), isRequired: false), Ct);

        Assert.False((await install.OmarSession.GetStateAsync(Ct)).ShouldAddAuthenticatorCode);
        Assert.Equal(6, (await install.OmarSettings.GetAsync(Ct)).MemberCapacity);
    }

    [Fact]
    public async Task A_password_reset_does_not_replace_the_code_so_the_member_still_signs_in_with_one()
    {
        Outbox outbox = new();
        await using Install install = await InstallAsync(HasanaServer.Email(outbox));
        string secret = await install.OmarAddsACodeAsync();
        await install.Server.Api<IPasswordResetService>().RequestAsync(new PasswordResetRequest { Email = OMAR_EMAIL }, Ct);

        CookieContainer browser = new();
        await install.Server.Api<IPasswordResetService>(browser).ResetAsync(
            new PasswordResetForm { Token = outbox.LastTokenTo(OMAR_EMAIL), Password = "a brand new passphrase" }, Ct);

        ISignInService signIn = install.Server.Api<ISignInService>(browser);
        Assert.Null((await signIn.GetStateAsync(Ct)).Person);
        PasswordSignIn newPassword = OmarSignIn() with { Password = "a brand new passphrase" };
        await AssertRefusedAsync(Refusal.AuthenticatorCodeRequired, () => signIn.SignInAsync(newPassword, Ct));
        await signIn.SignInAsync(newPassword with { Code = install.CodeFor(secret) }, Ct);
        Assert.Equal("Omar Haddad", (await signIn.GetStateAsync(Ct)).Person?.Name);
    }

    [Fact]
    public async Task After_five_wrong_codes_in_a_row_every_code_is_refused_alike_for_fifteen_minutes()
    {
        await using Install install = await InstallAsync();
        string secret = await install.OmarAddsACodeAsync();
        ISignInService signIn = install.Server.Api<ISignInService>(new CookieContainer());
        await install.FailSignInsAsync(secret, 5);

        await AssertRefusedAsync(Refusal.TooManyAuthenticatorCodeAttempts, () => signIn.SignInAsync(OmarSignIn(install.CodeFor(secret)), Ct));
        await AssertRefusedAsync(Refusal.TooManyAuthenticatorCodeAttempts, () => signIn.SignInAsync(OmarSignIn(install.WrongCode(secret)), Ct));
        install.Server.Clock.Advance(TimeSpan.FromMinutes(14));
        await AssertRefusedAsync(Refusal.TooManyAuthenticatorCodeAttempts, () => signIn.SignInAsync(OmarSignIn(install.CodeFor(secret)), Ct));
        install.Server.Clock.Advance(TimeSpan.FromMinutes(2));
        await signIn.SignInAsync(OmarSignIn(install.CodeFor(secret)), Ct);

        Assert.Equal("Omar Haddad", (await signIn.GetStateAsync(Ct)).Person?.Name);
    }

    [Fact]
    public async Task A_count_of_five_with_no_lock_time_written_is_locked_for_fifteen_minutes_and_then_recovers()
    {
        await using Install install = await InstallAsync();
        string secret = await install.OmarAddsACodeAsync();
        await using HasanaDbContext db = TestDatabase.Open(install.Database);
        await db.People.Where(person => person.Email == OMAR_EMAIL).ExecuteUpdateAsync(person => person
            .SetProperty(omar => omar.AuthenticatorFailedAttempts, 5)
            .SetProperty(omar => omar.AuthenticatorLockedUntil, (DateTimeOffset?)null), Ct);
        ISignInService signIn = install.Server.Api<ISignInService>(new CookieContainer());

        await AssertRefusedAsync(Refusal.TooManyAuthenticatorCodeAttempts, () => signIn.SignInAsync(OmarSignIn(install.CodeFor(secret)), Ct));
        install.Server.Clock.Advance(TimeSpan.FromMinutes(14));
        await AssertRefusedAsync(Refusal.TooManyAuthenticatorCodeAttempts, () => signIn.SignInAsync(OmarSignIn(install.CodeFor(secret)), Ct));
        install.Server.Clock.Advance(TimeSpan.FromMinutes(2));
        await signIn.SignInAsync(OmarSignIn(install.CodeFor(secret)), Ct);

        Assert.Equal("Omar Haddad", (await signIn.GetStateAsync(Ct)).Person?.Name);
    }

    [Fact]
    public async Task A_correct_code_starts_the_count_again()
    {
        await using Install install = await InstallAsync();
        string secret = await install.OmarAddsACodeAsync();
        ISignInService signIn = install.Server.Api<ISignInService>(new CookieContainer());
        await install.FailSignInsAsync(secret, 4);
        install.Server.Clock.Advance(TimeSpan.FromSeconds(31));
        await signIn.SignInAsync(OmarSignIn(install.CodeFor(secret)), Ct);

        await install.FailSignInsAsync(secret, 4);

        install.Server.Clock.Advance(TimeSpan.FromSeconds(31));
        await signIn.SignInAsync(OmarSignIn(install.CodeFor(secret)), Ct);
    }

    [Fact]
    public async Task Wrong_codes_when_removing_a_code_count_towards_the_same_limit()
    {
        await using Install install = await InstallAsync();
        string secret = await install.OmarAddsACodeAsync();
        for (int attempt = 0; attempt < 5; attempt++)
        {
            await AssertRefusedAsync(Refusal.WrongAuthenticatorCode,
                () => install.OmarCodes.RemoveAsync(new RemoveAuthenticatorCodeForm { Code = install.WrongCode(secret) }, Ct));
        }

        await AssertRefusedAsync(Refusal.TooManyAuthenticatorCodeAttempts,
            () => install.OmarCodes.RemoveAsync(new RemoveAuthenticatorCodeForm { Code = install.CodeFor(secret) }, Ct));
        await AssertRefusedAsync(Refusal.TooManyAuthenticatorCodeAttempts,
            () => install.Server.Api<ISignInService>(new CookieContainer()).SignInAsync(OmarSignIn(install.CodeFor(secret)), Ct));
        Assert.True((await install.OmarCodes.GetStatusAsync(Ct)).HasCode);
    }

    private static PasswordSignIn OmarSignIn(string code = "") =>
        new() { Email = OMAR_EMAIL, Password = InviteTests.INVITED_PASSWORD, Code = code };

    private static OrganisationSettingsForm Form(OrganisationSettings settings, bool isRequired)
    {
        OrganisationSettingsForm form = settings.ToForm();
        form.IsAuthenticatorCodeRequired = isRequired;
        return form;
    }

    private static async Task AssertRefusedAsync(Refusal expected, Func<Task> call) =>
        Assert.Equal(expected, (await Assert.ThrowsAsync<RefusedException>(call)).Reason);

    /// <summary>
    ///     A set-up install with the workspace admin signed in in one browser, and Omar, a member with a password
    ///     account who accepted an invite, in another.
    /// </summary>
    private async Task<Install> InstallAsync(Action<Microsoft.AspNetCore.Hosting.IWebHostBuilder>? configure = null)
    {
        string database = await postgres.CreateDatabaseAsync();
        HasanaServer server = new(database, configure);
        CookieContainer adminBrowser = new();
        await server.Api<ISetupService>(adminBrowser).SetUpAsync(SetupTests.Form(), Ct);
        SentInvite sent = await server.Api<IInviteService>(adminBrowser).InviteAsync(InviteTests.Form(), Ct);
        CookieContainer omarBrowser = new();
        await server.Api<IInviteService>(omarBrowser).AcceptAsync(InviteTests.Accept(sent.Token), Ct);
        return new Install(server, database, adminBrowser, omarBrowser);
    }

    /// <summary>A set-up server, and the APIs as its workspace admin and Omar call them.</summary>
    private sealed class Install(HasanaServer server, string database, CookieContainer adminBrowser, CookieContainer omarBrowser) : IAsyncDisposable
    {
        public HasanaServer Server { get; } = server;

        public string Database { get; } = database;

        public CookieContainer AdminBrowser { get; } = adminBrowser;

        public IAuthenticatorCodeService OmarCodes { get; } = server.Api<IAuthenticatorCodeService>(omarBrowser);

        public ISignInService OmarSession { get; } = server.Api<ISignInService>(omarBrowser);

        public IOrganisationSettingsService OmarSettings { get; } = server.Api<IOrganisationSettingsService>(omarBrowser);

        public IOrganisationSettingsService AdminSettings { get; } = server.Api<IOrganisationSettingsService>(adminBrowser);

        public ValueTask DisposeAsync() => Server.DisposeAsync();

        /// <summary>The code an authenticator app holding <paramref name="secret" /> shows now.</summary>
        public string CodeFor(string secret) => new AuthenticatorSecret(secret).CodeAt(AuthenticatorSecret.StepAt(Server.Clock.GetUtcNow()));

        /// <summary>A code that matches <paramref name="secret" /> in no step near now.</summary>
        public string WrongCode(string secret) => new AuthenticatorSecret(secret).CodeAt(AuthenticatorSecret.StepAt(Server.Clock.GetUtcNow()) + 100);

        /// <summary>Omar sets up and adds a code, as with an authenticator app; its secret.</summary>
        public async Task<string> OmarAddsACodeAsync()
        {
            AuthenticatorSetup setup = await OmarCodes.StartSetupAsync(Ct);
            await OmarCodes.AddAsync(new AddAuthenticatorCodeForm { Secret = setup.Secret, Code = CodeFor(setup.Secret) }, Ct);
            return setup.Secret;
        }

        /// <summary>Omar's sign-in is tried with <paramref name="count" /> wrong codes, each refused as wrong.</summary>
        public async Task FailSignInsAsync(string secret, int count)
        {
            ISignInService signIn = Server.Api<ISignInService>(new CookieContainer());
            for (int attempt = 0; attempt < count; attempt++)
                await AssertRefusedAsync(Refusal.WrongAuthenticatorCode, () => signIn.SignInAsync(OmarSignIn(WrongCode(secret)), Ct));
        }

        public async Task AdminRequiresCodesAsync()
        {
            OrganisationSettings settings = await AdminSettings.GetAsync(Ct);
            await AdminSettings.ChangeAsync(AuthenticatorCodeTests.Form(settings, isRequired: true), Ct);
        }
    }
}
