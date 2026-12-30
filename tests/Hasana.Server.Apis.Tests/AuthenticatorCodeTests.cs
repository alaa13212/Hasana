using System.Net;
using Hasana.Application.AuthenticatorCodes;
using Hasana.Application.Import;
using Hasana.Application.Invites;
using Hasana.Application.Localisation;
using Hasana.Application.PasswordResets;
using Hasana.Application.Refusals;
using Hasana.Application.Settings;
using Hasana.Application.Setup;
using Hasana.Application.SignIn;
using Hasana.Domain.AuthenticatorCodes;
using Hasana.Domain.Localisation;
using Hasana.Domain.People;
using Hasana.Infrastructure.Database;
using Hasana.RemoteService;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Hasana.Server.Apis.Tests;

public sealed class AuthenticatorCodeTests(PostgresContainer postgres)
{
    private const string SETTINGS_CALL = $"/{RemoteRoutes.PREFIX}/OrganisationSettingsService/Get";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Setup_offers_a_secret_with_an_address_an_authenticator_app_opens_and_a_QR_code()
    {
        await using Install install = await SharedInstallAsync();

        AuthenticatorSetup setup = await install.OmarCodes.StartSetupAsync(Ct);

        Assert.True(AuthenticatorSecret.IsValid(setup.Secret));
        Assert.StartsWith($"otpauth://totp/Al-Noor%20Studio:{Uri.EscapeDataString(install.OmarEmail)}?", setup.Address, StringComparison.Ordinal);
        Assert.Contains($"secret={setup.Secret}", setup.Address, StringComparison.Ordinal);
        Assert.Contains("issuer=Al-Noor%20Studio", setup.Address, StringComparison.Ordinal);
        Assert.StartsWith("M4,4", setup.QrCode.Path, StringComparison.Ordinal);
        AuthenticatorSetup next = await install.OmarCodes.StartSetupAsync(Ct);
        Assert.NotEqual(setup.Secret, next.Secret);
        Assert.NotEqual(setup.QrCode.Path, next.QrCode.Path);
    }

    [Fact]
    public async Task The_longest_organisation_name_still_gives_a_QR_code_a_camera_can_read()
    {
        await using Install install = await OwnInstallAsync();
        await using HasanaDbContext db = install.Server.OpenDatabase();
        await db.Organisations.ExecuteUpdateAsync(update => update.SetProperty(organisation => organisation.Name, new string('漢', 200)), Ct);

        AuthenticatorSetup setup = await install.OmarCodes.StartSetupAsync(Ct);

        Assert.InRange(setup.QrCode.Size, 29, 100);
    }

    [Fact]
    public async Task A_member_adds_an_authenticator_code_and_sign_in_then_asks_for_it()
    {
        await using Install install = await SharedInstallAsync();

        string secret = await install.OmarAddsACodeAsync();

        Assert.True((await install.OmarCodes.GetStatusAsync(Ct)).HasCode);
        ISignInService signIn = install.Server.Api<ISignInService>(new CookieContainer());
        await AssertRefusedAsync(Refusal.AuthenticatorCodeRequired, () => signIn.SignInAsync(install.OmarSignIn(), Ct));
        await AssertRefusedAsync(Refusal.WrongAuthenticatorCode, () => signIn.SignInAsync(install.OmarSignIn(install.WrongCode(secret)), Ct));
        Assert.Null((await signIn.GetStateAsync(Ct)).Person);
        await signIn.SignInAsync(install.OmarSignIn(install.CodeFor(secret)), Ct);
        Assert.Equal("Omar Haddad", (await signIn.GetStateAsync(Ct)).Person?.Name);
    }

    [Fact]
    public async Task One_persons_authenticator_secret_signs_in_nobody_else()
    {
        await using Install install = await SharedInstallAsync();
        Install other = await InviteOmarAsync(install.Server, install.AdminBrowser);
        string secret = await install.OmarAddsACodeAsync();
        await other.OmarAddsACodeAsync();
        await using HasanaDbContext db = install.Server.OpenDatabase();
        string? moved = await db.People.Where(person => person.Email == install.OmarEmail).Select(person => person.EncryptedAuthenticatorSecret).SingleAsync(Ct);
        await db.People.Where(person => person.Email == other.OmarEmail).ExecuteUpdateAsync(set => set.SetProperty(person => person.EncryptedAuthenticatorSecret, moved), Ct);
        ISignInService signIn = install.Server.Api<ISignInService>(new CookieContainer());

        await Assert.ThrowsAnyAsync<Exception>(() => signIn.SignInAsync(other.OmarSignIn(install.CodeFor(secret)), Ct));

        Assert.Null((await signIn.GetStateAsync(Ct)).Person);
        await install.Server.Api<ISignInService>(new CookieContainer()).SignInAsync(install.OmarSignIn(install.CodeFor(secret)), Ct);
    }

    [Fact]
    public async Task A_wrong_password_is_refused_the_same_way_whether_or_not_the_account_has_a_code()
    {
        await using Install install = await SharedInstallAsync();
        string secret = await install.OmarAddsACodeAsync();
        ISignInService signIn = install.Server.Api<ISignInService>(new CookieContainer());

        PasswordSignIn wrongPassword = install.OmarSignIn(install.CodeFor(secret)) with { Password = "not the right password" };

        await AssertRefusedAsync(Refusal.WrongEmailOrPassword, () => signIn.SignInAsync(wrongPassword, Ct));
    }

    [Fact]
    public async Task A_code_that_does_not_match_adds_nothing()
    {
        await using Install install = await SharedInstallAsync();
        AuthenticatorSetup setup = await install.OmarCodes.StartSetupAsync(Ct);

        await AssertRefusedAsync(Refusal.WrongAuthenticatorCode,
            () => install.OmarCodes.AddAsync(install.AddForm(setup.Secret, install.WrongCode(setup.Secret)), Ct));

        Assert.False((await install.OmarCodes.GetStatusAsync(Ct)).HasCode);
        await install.Server.Api<ISignInService>(new CookieContainer()).SignInAsync(install.OmarSignIn(), Ct);
    }

    [Fact]
    public async Task A_wrong_password_adds_nothing_however_right_the_code_is()
    {
        await using Install install = await SharedInstallAsync();
        AuthenticatorSetup setup = await install.OmarCodes.StartSetupAsync(Ct);

        await install.FailPasswordsAsync(setup.Secret, 1);

        Assert.False((await install.OmarCodes.GetStatusAsync(Ct)).HasCode);
        await install.Server.Api<ISignInService>(new CookieContainer()).SignInAsync(install.OmarSignIn(), Ct);
    }

    [Fact]
    public async Task After_five_wrong_passwords_in_a_row_the_right_one_adds_nothing_for_fifteen_minutes()
    {
        await using Install install = await SharedInstallAsync();
        AuthenticatorSetup setup = await install.OmarCodes.StartSetupAsync(Ct);
        await install.FailPasswordsAsync(setup.Secret, 5);

        await AssertRefusedAsync(Refusal.TooManyPasswordAttempts,
            () => install.OmarCodes.AddAsync(install.AddForm(setup.Secret, install.CodeFor(setup.Secret)), Ct));
        install.Server.Clock.Advance(TimeSpan.FromMinutes(14));
        await AssertRefusedAsync(Refusal.TooManyPasswordAttempts,
            () => install.OmarCodes.AddAsync(install.AddForm(setup.Secret, install.CodeFor(setup.Secret)), Ct));
        Assert.False((await install.OmarCodes.GetStatusAsync(Ct)).HasCode);
        install.Server.Clock.Advance(TimeSpan.FromMinutes(2));
        await install.OmarCodes.AddAsync(install.AddForm(setup.Secret, install.CodeFor(setup.Secret)), Ct);

        Assert.True((await install.OmarCodes.GetStatusAsync(Ct)).HasCode);
    }

    [Fact]
    public async Task Wrong_passwords_before_the_right_one_leave_every_attempt_at_a_code()
    {
        await using Install install = await SharedInstallAsync();
        AuthenticatorSetup setup = await install.OmarCodes.StartSetupAsync(Ct);
        await install.FailPasswordsAsync(setup.Secret, 4);
        await install.OmarCodes.AddAsync(install.AddForm(setup.Secret, install.CodeFor(setup.Secret)), Ct);

        await install.FailSignInsAsync(setup.Secret, 4);

        install.Server.Clock.Advance(TimeSpan.FromSeconds(31));
        await install.Server.Api<ISignInService>(new CookieContainer()).SignInAsync(install.OmarSignIn(install.CodeFor(setup.Secret)), Ct);
    }

    [Fact]
    public async Task Wrong_codes_while_adding_do_not_use_up_the_attempts_at_the_password()
    {
        await using Install install = await SharedInstallAsync();
        AuthenticatorSetup setup = await install.OmarCodes.StartSetupAsync(Ct);
        for (int attempt = 0; attempt < 6; attempt++)
        {
            await AssertRefusedAsync(Refusal.WrongAuthenticatorCode,
                () => install.OmarCodes.AddAsync(install.AddForm(setup.Secret, install.WrongCode(setup.Secret)), Ct));
        }

        await install.OmarCodes.AddAsync(install.AddForm(setup.Secret, install.CodeFor(setup.Secret)), Ct);

        Assert.True((await install.OmarCodes.GetStatusAsync(Ct)).HasCode);
    }

    [Fact]
    public async Task The_code_that_adds_the_authenticator_neither_signs_in_nor_removes_it_and_the_next_one_does()
    {
        await using Install install = await SharedInstallAsync();
        AuthenticatorSetup setup = await install.OmarCodes.StartSetupAsync(Ct);
        string used = install.CodeFor(setup.Secret);
        await install.OmarCodes.AddAsync(install.AddForm(setup.Secret, used), Ct);
        ISignInService signIn = install.Server.Api<ISignInService>(new CookieContainer());

        await AssertRefusedAsync(Refusal.WrongAuthenticatorCode, () => signIn.SignInAsync(install.OmarSignIn(used), Ct));
        await AssertRefusedAsync(Refusal.WrongAuthenticatorCode,
            () => install.OmarCodes.RemoveAsync(new RemoveAuthenticatorCodeForm { Code = used }, Ct));
        install.Server.Clock.Advance(TimeSpan.FromSeconds(31));
        await signIn.SignInAsync(install.OmarSignIn(install.CodeFor(setup.Secret)), Ct);

        Assert.Equal("Omar Haddad", (await signIn.GetStateAsync(Ct)).Person?.Name);
    }

    [Fact]
    public async Task Of_two_authenticators_added_at_once_one_is_kept_and_the_other_refused()
    {
        await using Install install = await OwnInstallAsync();
        string[] secrets = [AuthenticatorSecret.Create().Text, AuthenticatorSecret.Create().Text];
        await using HasanaDbContext db = install.Server.OpenDatabase();
        await using IDbContextTransaction rival = await db.Database.BeginTransactionAsync(Ct);
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM people WHERE email = {install.OmarEmail} FOR NO KEY UPDATE", Ct);

        IAuthenticatorCodeService codes = install.OmarCodes;
        AddAuthenticatorCodeForm[] forms = secrets.Select(secret => install.AddForm(secret, install.CodeFor(secret))).ToArray();
        Task<Refusal?>[] adding = forms.Select(form => TestWorkspace.OutcomeAsync(() => codes.AddAsync(form, Ct))).ToArray();
        await install.Server.WaitForBlockedAsync(2);
        await rival.CommitAsync(Ct);
        Refusal?[] outcomes = await Task.WhenAll(adding);

        Assert.Equal([null, Refusal.AuthenticatorCodeAlreadySet], outcomes.Order());
        install.Server.Clock.Advance(TimeSpan.FromSeconds(31));
        string kept = secrets[Array.IndexOf(outcomes, null)];
        await install.Server.Api<ISignInService>(new CookieContainer()).SignInAsync(install.OmarSignIn(install.CodeFor(kept)), Ct);
    }

    [Fact]
    public async Task A_password_replaced_while_it_is_checked_adds_nothing_and_counts_as_a_wrong_one()
    {
        await using Install install = await OwnInstallAsync();
        string secret = AuthenticatorSecret.Create().Text;
        string email = install.OmarEmail;
        await using HasanaDbContext db = install.Server.OpenDatabase();
        await using IDbContextTransaction reset = await db.Database.BeginTransactionAsync(Ct);
        string newHash = new PasswordHasher<Person>().HashPassword(new Person(), "a brand new passphrase");
        await db.People.Where(person => person.Email == email).ExecuteUpdateAsync(person => person.SetProperty(omar => omar.PasswordHash, newHash), Ct);

        IAuthenticatorCodeService codes = install.OmarCodes;
        AddAuthenticatorCodeForm form = install.AddForm(secret, install.CodeFor(secret));
        Task<Refusal?> adding = TestWorkspace.OutcomeAsync(() => codes.AddAsync(form, Ct));
        await install.Server.WaitForBlockedAsync(1);
        await reset.CommitAsync(Ct);

        Assert.Equal(Refusal.WrongPassword, await adding);
        Assert.False((await install.OmarCodes.GetStatusAsync(Ct)).HasCode);
        Assert.Equal(1, await db.People.Where(person => person.Email == email).Select(person => person.AuthenticatorFailedAttempts).SingleAsync(Ct));
    }

    [Fact]
    public async Task A_blank_password_is_refused_without_counting_even_when_the_form_says_none_is_asked_for()
    {
        await using Install install = await SharedInstallAsync();
        AuthenticatorSetup setup = await install.OmarCodes.StartSetupAsync(Ct);
        Assert.True((await install.OmarCodes.GetStatusAsync(Ct)).IsPasswordAsked);
        for (int attempt = 0; attempt < 6; attempt++)
        {
            await AssertRefusedAsync(Refusal.WrongPassword, () => install.OmarCodes.AddAsync(
                new AddAuthenticatorCodeForm { Secret = setup.Secret, IsPasswordAsked = false, Password = " ", Code = install.CodeFor(setup.Secret) }, Ct));
        }

        await install.OmarCodes.AddAsync(install.AddForm(setup.Secret, install.CodeFor(setup.Secret)), Ct);

        Assert.True((await install.OmarCodes.GetStatusAsync(Ct)).HasCode);
    }

    [Fact]
    public async Task A_workspace_admin_held_back_after_an_admin_sign_in_link_adds_a_code_without_a_password()
    {
        await using Install install = await OwnInstallAsync();
        string secret = await install.AdminAddsACodeAsync();
        await install.AdminRequiresCodesAsync();
        install.Server.Clock.Advance(TimeSpan.FromSeconds(31));
        await install.AdminCodes.RemoveAsync(new RemoveAuthenticatorCodeForm { Code = install.CodeFor(secret) }, Ct);
        (_, string token) = await AdminSignInLinkTests.IssueAsync(install.Server);
        CookieContainer browser = new();
        await install.Server.Api<ISignInService>(browser).SignInWithAdminSignInLinkAsync(new OpenedAdminSignInLink { Token = token }, Ct);

        await install.AssertAddsWithoutPasswordAsync(browser);
    }

    [Fact]
    public async Task A_member_held_back_after_signing_in_through_the_provider_adds_a_code_without_a_password()
    {
        await using Install install = await OwnInstallAsync();
        await SignInProviderTests.ConnectAsync(install.Server, install.AdminBrowser);
        await install.AdminRequiresCodesAsync();
        CookieContainer browser = new();
        await install.Server.SignInThroughProviderAsync(browser, new ProviderAccount("omar", install.OmarEmail));

        await install.AssertAddsWithoutPasswordAsync(browser);
    }

    [Fact]
    public async Task A_secret_that_is_not_one_Hasana_would_offer_adds_nothing()
    {
        await using Install install = await SharedInstallAsync();

        await AssertRefusedAsync(Refusal.WrongAuthenticatorCode,
            () => install.OmarCodes.AddAsync(install.AddForm("AAAA", "000000"), Ct));

        Assert.False((await install.OmarCodes.GetStatusAsync(Ct)).HasCode);
    }

    [Fact]
    public async Task A_member_with_a_code_cannot_add_another_until_they_remove_it()
    {
        await using Install install = await SharedInstallAsync();
        await install.OmarAddsACodeAsync();
        AuthenticatorSetup setup = await install.OmarCodes.StartSetupAsync(Ct);

        await AssertRefusedAsync(Refusal.AuthenticatorCodeAlreadySet,
            () => install.OmarCodes.AddAsync(install.AddForm(setup.Secret, install.CodeFor(setup.Secret)), Ct));
    }

    [Fact]
    public async Task A_member_removes_their_code_with_a_current_one_and_signs_in_with_the_password_alone_again()
    {
        await using Install install = await SharedInstallAsync();
        string secret = await install.OmarAddsACodeAsync();

        await AssertRefusedAsync(Refusal.WrongAuthenticatorCode,
            () => install.OmarCodes.RemoveAsync(new RemoveAuthenticatorCodeForm { Code = install.WrongCode(secret) }, Ct));
        Assert.True((await install.OmarCodes.GetStatusAsync(Ct)).HasCode);
        await install.OmarCodes.RemoveAsync(new RemoveAuthenticatorCodeForm { Code = install.CodeFor(secret) }, Ct);

        Assert.False((await install.OmarCodes.GetStatusAsync(Ct)).HasCode);
        ISignInService signIn = install.Server.Api<ISignInService>(new CookieContainer());
        await signIn.SignInAsync(install.OmarSignIn(), Ct);
        Assert.Equal("Omar Haddad", (await signIn.GetStateAsync(Ct)).Person?.Name);
    }

    [Fact]
    public async Task A_member_without_a_code_has_none_to_remove()
    {
        await using Install install = await SharedInstallAsync();

        await AssertRefusedAsync(Refusal.AuthenticatorCodeNotSet,
            () => install.OmarCodes.RemoveAsync(new RemoveAuthenticatorCodeForm { Code = "000000" }, Ct));
    }

    [Fact]
    public async Task A_code_works_once_and_the_next_one_works_after_the_step_moves_on()
    {
        await using Install install = await SharedInstallAsync();
        string secret = await install.OmarAddsACodeAsync();
        string used = install.CodeFor(secret);
        await install.Server.Api<ISignInService>(new CookieContainer()).SignInAsync(install.OmarSignIn(used), Ct);
        ISignInService signIn = install.Server.Api<ISignInService>(new CookieContainer());

        await AssertRefusedAsync(Refusal.WrongAuthenticatorCode, () => signIn.SignInAsync(install.OmarSignIn(used), Ct));
        install.Server.Clock.Advance(TimeSpan.FromSeconds(31));
        await signIn.SignInAsync(install.OmarSignIn(install.CodeFor(secret)), Ct);

        Assert.Equal("Omar Haddad", (await signIn.GetStateAsync(Ct)).Person?.Name);
    }

    [Fact]
    public async Task Only_a_password_account_has_an_authenticator_code()
    {
        await using Install install = await SharedInstallAsync();
        string email = install.OmarEmail;
        await using HasanaDbContext db = install.Server.OpenDatabase();
        await db.People.Where(person => person.Email == email).ExecuteUpdateAsync(person => person.SetProperty(omar => omar.PasswordHash, (string?)null), Ct);

        string secret = AuthenticatorSecret.Create().Text;

        Assert.False((await install.OmarCodes.GetStatusAsync(Ct)).HasPasswordAccount);
        await AssertRefusedAsync(Refusal.NoPasswordAccount, () => install.OmarCodes.StartSetupAsync(Ct));
        await AssertRefusedAsync(Refusal.NoPasswordAccount,
            () => install.OmarCodes.AddAsync(install.AddForm(secret, install.CodeFor(secret)), Ct));
    }

    [Fact]
    public async Task Without_a_session_nobody_adds_or_removes_a_code()
    {
        await using Install install = await SharedInstallAsync();
        IAuthenticatorCodeService nobody = install.Server.Api<IAuthenticatorCodeService>(new CookieContainer());

        RemoteServiceException refused = await Assert.ThrowsAsync<RemoteServiceException>(() => nobody.StartSetupAsync(Ct));

        Assert.Equal((int)HttpStatusCode.Unauthorized, refused.StatusCode);
    }

    [Fact]
    public async Task A_workspace_admin_requires_codes_and_a_member_without_one_must_add_it_before_continuing()
    {
        await using Install install = await OwnInstallAsync();
        Assert.False((await install.OmarSession.GetStateAsync(Ct)).ShouldAddAuthenticatorCode);

        await install.AdminRequiresCodesAsync();

        Assert.True((await install.OmarSession.GetStateAsync(Ct)).ShouldAddAuthenticatorCode);
        Assert.True((await install.OmarCodes.GetStatusAsync(Ct)).ShouldAddCode);
        RemoteServiceException blocked = await Assert.ThrowsAsync<RemoteServiceException>(() => install.OmarSettings.GetAsync(Ct));
        Assert.Equal((int)HttpStatusCode.Forbidden, blocked.StatusCode);
        await install.FailPasswordsAsync((await install.OmarCodes.StartSetupAsync(Ct)).Secret, 1);
        Assert.True((await install.OmarSession.GetStateAsync(Ct)).ShouldAddAuthenticatorCode);
        await install.OmarAddsACodeAsync();
        Assert.False((await install.OmarSession.GetStateAsync(Ct)).ShouldAddAuthenticatorCode);
        Assert.Equal(6, (await install.OmarSettings.GetAsync(Ct)).MemberCapacity);
    }

    [Fact]
    public async Task A_member_who_must_add_a_code_can_still_pick_their_language()
    {
        await using Install install = await OwnInstallAsync();
        await install.AdminRequiresCodesAsync();

        await install.OmarLanguage.SaveAsync(Language.ARABIC, Ct);

        await using HasanaDbContext db = install.Server.OpenDatabase();
        Assert.Equal(Language.ARABIC, await db.People.Where(person => person.Name == "Omar Haddad").Select(person => person.Language).SingleAsync(Ct));
    }

    [Fact]
    public async Task The_requirement_holds_a_member_who_signs_in_afterwards_and_not_the_workspace_admin_who_had_to_add_a_code()
    {
        await using Install install = await OwnInstallAsync();
        await install.AdminRequiresCodesAsync();

        ISignInService signIn = install.Server.Api<ISignInService>(new CookieContainer());
        await signIn.SignInAsync(install.OmarSignIn(), Ct);

        Assert.True((await signIn.GetStateAsync(Ct)).ShouldAddAuthenticatorCode);
        Assert.False((await install.Server.Api<ISignInService>(install.AdminBrowser).GetStateAsync(Ct)).ShouldAddAuthenticatorCode);
    }

    [Fact]
    public async Task A_workspace_admin_without_a_code_cannot_require_them_and_sees_whom_it_holds_back()
    {
        await using Install install = await OwnInstallAsync();
        OrganisationSettings settings = await install.AdminSettings.GetAsync(Ct);

        await AssertRefusedAsync(Refusal.OwnAuthenticatorCodeMissing, () => install.AdminSettings.ChangeAsync(Form(settings, isRequired: true), Ct));

        Assert.False((await install.AdminSettings.GetAsync(Ct)).IsAuthenticatorCodeRequired);
        Assert.Equal(new MissingAuthenticatorCodes(2, IsOwnMissing: true), await install.AdminSettings.GetMissingAuthenticatorCodesAsync(Ct));
        await install.AdminAddsACodeAsync();
        Assert.Equal(new MissingAuthenticatorCodes(1, IsOwnMissing: false), await install.AdminSettings.GetMissingAuthenticatorCodesAsync(Ct));
        await install.OmarAddsACodeAsync();
        Assert.Equal(new MissingAuthenticatorCodes(0, IsOwnMissing: false), await install.AdminSettings.GetMissingAuthenticatorCodesAsync(Ct));
        await AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => install.OmarSettings.GetMissingAuthenticatorCodesAsync(Ct));
    }

    [Fact]
    public async Task Requiring_codes_while_the_admins_own_code_is_being_removed_is_refused()
    {
        await using Install install = await OwnInstallAsync();
        await install.AdminAddsACodeAsync();
        OrganisationSettingsForm form = Form(await install.AdminSettings.GetAsync(Ct), isRequired: true);
        await using HasanaDbContext db = install.Server.OpenDatabase();
        await using IDbContextTransaction removal = await db.Database.BeginTransactionAsync(Ct);
        await db.People.Where(person => person.IsWorkspaceAdmin)
            .ExecuteUpdateAsync(person => person.SetProperty(admin => admin.EncryptedAuthenticatorSecret, (string?)null), Ct);

        IOrganisationSettingsService settings = install.AdminSettings;
        Task<Refusal?> requiring = TestWorkspace.OutcomeAsync(() => settings.ChangeAsync(form, Ct));
        await install.Server.WaitForBlockedAsync(1);
        await removal.CommitAsync(Ct);

        Assert.Equal(Refusal.OwnAuthenticatorCodeMissing, await requiring);
        Assert.False((await settings.GetAsync(Ct)).IsAuthenticatorCodeRequired);
    }

    [Fact]
    public async Task A_deactivated_person_is_not_counted_among_those_held_back()
    {
        await using Install install = await OwnInstallAsync();
        await using HasanaDbContext db = install.Server.OpenDatabase();
        string email = install.OmarEmail;
        DateTimeOffset now = install.Server.Clock.GetUtcNow();
        await db.People.Where(person => person.Email == email).ExecuteUpdateAsync(person => person.SetProperty(omar => omar.DeactivatedAt, now), Ct);

        Assert.Equal(new MissingAuthenticatorCodes(1, IsOwnMissing: true), await install.AdminSettings.GetMissingAuthenticatorCodesAsync(Ct));
    }

    [Fact]
    public async Task Nobody_is_held_back_while_password_sign_in_is_off()
    {
        await using Install install = await OwnInstallAsync();
        await SignInProviderTests.ConnectAsync(install.Server, install.AdminBrowser);
        await SignInProviderTests.TurnPasswordSignInOffAsync(install.Server, install.AdminBrowser);

        Assert.Equal(new MissingAuthenticatorCodes(0, IsOwnMissing: true), await install.AdminSettings.GetMissingAuthenticatorCodesAsync(Ct));
    }

    [Fact]
    public async Task A_call_held_back_for_a_missing_code_is_marked_so_and_no_other_refused_call_is()
    {
        await using Install install = await OwnInstallAsync();
        await install.AdminRequiresCodesAsync();
        using HttpClient omar = install.Server.CreateDefaultClient(new CookieContainerHandler(install.OmarBrowser));
        using HttpClient admin = install.Server.CreateDefaultClient(new CookieContainerHandler(install.AdminBrowser));

        HttpResponseMessage held = await omar.PostAsJsonAsync(SETTINGS_CALL, Array.Empty<object>(), Ct);
        HttpResponseMessage allowed = await admin.PostAsJsonAsync(SETTINGS_CALL, Array.Empty<object>(), Ct);

        Assert.Equal(HttpStatusCode.Forbidden, held.StatusCode);
        Assert.True(held.Headers.Contains(IAuthenticatorCodeGate.HELD_BACK_HEADER));
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        Assert.False(allowed.Headers.Contains(IAuthenticatorCodeGate.HELD_BACK_HEADER));
        await install.OmarAddsACodeAsync();
        HttpResponseMessage notAllowed = await omar.GetAsync($"/{RawCrawlRoutes.PREFIX}/1", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, notAllowed.StatusCode);
        Assert.False(notAllowed.Headers.Contains(IAuthenticatorCodeGate.HELD_BACK_HEADER));
    }

    [Fact]
    public async Task A_code_typed_with_the_space_the_app_shows_is_taken_everywhere()
    {
        await using Install install = await SharedInstallAsync();
        AuthenticatorSetup setup = await install.OmarCodes.StartSetupAsync(Ct);
        await install.OmarCodes.AddAsync(install.AddForm(setup.Secret, Spaced(install.CodeFor(setup.Secret))), Ct);
        install.Server.Clock.Advance(TimeSpan.FromSeconds(31));

        await install.Server.Api<ISignInService>(new CookieContainer()).SignInAsync(install.OmarSignIn(Spaced(install.CodeFor(setup.Secret))), Ct);
        install.Server.Clock.Advance(TimeSpan.FromSeconds(31));
        await install.OmarCodes.RemoveAsync(new RemoveAuthenticatorCodeForm { Code = Spaced(install.CodeFor(setup.Secret)) }, Ct);

        Assert.False((await install.OmarCodes.GetStatusAsync(Ct)).HasCode);
    }

    [Fact]
    public async Task A_workspace_admin_who_has_a_code_keeps_working_when_they_require_codes_and_lifts_the_requirement_again()
    {
        await using Install install = await OwnInstallAsync();
        IAuthenticatorCodeService adminCodes = install.Server.Api<IAuthenticatorCodeService>(install.AdminBrowser);
        AuthenticatorSetup setup = await adminCodes.StartSetupAsync(Ct);
        await adminCodes.AddAsync(new AddAuthenticatorCodeForm { Secret = setup.Secret, Password = SetupTests.PASSWORD, Code = install.CodeFor(setup.Secret) }, Ct);

        await install.AdminRequiresCodesAsync();
        Assert.True((await install.AdminSettings.GetAsync(Ct)).IsAuthenticatorCodeRequired);
        await install.AdminSettings.ChangeAsync(Form(await install.AdminSettings.GetAsync(Ct), isRequired: false), Ct);

        Assert.False((await install.OmarSession.GetStateAsync(Ct)).ShouldAddAuthenticatorCode);
        Assert.Equal(6, (await install.OmarSettings.GetAsync(Ct)).MemberCapacity);
    }

    [Fact]
    public async Task A_password_reset_does_not_replace_the_code_so_the_member_still_signs_in_with_one()
    {
        HasanaSession server = postgres.EmailSession();
        Outbox outbox = server.Outbox;
        await using Install install = await InviteOmarAsync(server, postgres.NewAdminBrowser());
        string secret = await install.OmarAddsACodeAsync();
        await install.Server.RequestPasswordResetAsync(install.OmarEmail);

        CookieContainer browser = new();
        IPasswordResetService resets = install.Server.Api<IPasswordResetService>(browser);
        Assert.True((await resets.OpenAsync(outbox.LastTokenTo(install.OmarEmail), Ct)).HasAuthenticatorCode);
        SavedPassword saved = await resets.ResetAsync(new PasswordResetForm { Token = outbox.LastTokenTo(install.OmarEmail), Password = "a brand new passphrase" }, Ct);
        Assert.Equal(SavedPassword.ForSignInWithCode, saved);

        ISignInService signIn = install.Server.Api<ISignInService>(browser);
        Assert.Null((await signIn.GetStateAsync(Ct)).Person);
        PasswordSignIn newPassword = install.OmarSignIn() with { Password = "a brand new passphrase" };
        await AssertRefusedAsync(Refusal.AuthenticatorCodeRequired, () => signIn.SignInAsync(newPassword, Ct));
        await signIn.SignInAsync(newPassword with { Code = install.CodeFor(secret) }, Ct);
        Assert.Equal("Omar Haddad", (await signIn.GetStateAsync(Ct)).Person?.Name);
    }

    [Fact]
    public async Task After_five_wrong_codes_in_a_row_every_code_is_refused_alike_for_fifteen_minutes()
    {
        await using Install install = await SharedInstallAsync();
        string secret = await install.OmarAddsACodeAsync();
        ISignInService signIn = install.Server.Api<ISignInService>(new CookieContainer());
        await install.FailSignInsAsync(secret, 5);

        await AssertRefusedAsync(Refusal.TooManyAuthenticatorCodeAttempts, () => signIn.SignInAsync(install.OmarSignIn(install.WrongCode(secret)), Ct));
        await install.AssertLockedForFifteenMinutesAsync(signIn, secret);
    }

    [Fact]
    public async Task A_count_of_five_with_no_lock_time_written_is_locked_for_fifteen_minutes_and_then_recovers()
    {
        await using Install install = await SharedInstallAsync();
        string secret = await install.OmarAddsACodeAsync();
        string email = install.OmarEmail;
        await using HasanaDbContext db = install.Server.OpenDatabase();
        await db.People.Where(person => person.Email == email).ExecuteUpdateAsync(person => person
            .SetProperty(omar => omar.AuthenticatorFailedAttempts, 5)
            .SetProperty(omar => omar.AuthenticatorLockedUntil, (DateTimeOffset?)null), Ct);
        ISignInService signIn = install.Server.Api<ISignInService>(new CookieContainer());

        await install.AssertLockedForFifteenMinutesAsync(signIn, secret);
    }

    [Fact]
    public async Task A_correct_code_starts_the_count_again()
    {
        await using Install install = await SharedInstallAsync();
        string secret = await install.OmarAddsACodeAsync();
        ISignInService signIn = install.Server.Api<ISignInService>(new CookieContainer());
        await install.FailSignInsAsync(secret, 4);
        install.Server.Clock.Advance(TimeSpan.FromSeconds(31));
        await signIn.SignInAsync(install.OmarSignIn(install.CodeFor(secret)), Ct);

        await install.FailSignInsAsync(secret, 4);

        install.Server.Clock.Advance(TimeSpan.FromSeconds(31));
        await signIn.SignInAsync(install.OmarSignIn(install.CodeFor(secret)), Ct);
    }

    [Fact]
    public async Task Wrong_codes_when_removing_a_code_count_towards_the_same_limit()
    {
        await using Install install = await SharedInstallAsync();
        string secret = await install.OmarAddsACodeAsync();
        for (int attempt = 0; attempt < 5; attempt++)
        {
            await AssertRefusedAsync(Refusal.WrongAuthenticatorCode,
                () => install.OmarCodes.RemoveAsync(new RemoveAuthenticatorCodeForm { Code = install.WrongCode(secret) }, Ct));
        }

        await AssertRefusedAsync(Refusal.TooManyAuthenticatorCodeAttempts,
            () => install.OmarCodes.RemoveAsync(new RemoveAuthenticatorCodeForm { Code = install.CodeFor(secret) }, Ct));
        await AssertRefusedAsync(Refusal.TooManyAuthenticatorCodeAttempts,
            () => install.Server.Api<ISignInService>(new CookieContainer()).SignInAsync(install.OmarSignIn(install.CodeFor(secret)), Ct));
        Assert.True((await install.OmarCodes.GetStatusAsync(Ct)).HasCode);
    }

    /// <summary><paramref name="code" /> as an authenticator app shows it, such as 860 455.</summary>
    private static string Spaced(string code) => $"{code[..3]} {code[3..]}";

    private static OrganisationSettingsForm Form(OrganisationSettings settings, bool isRequired)
    {
        OrganisationSettingsForm form = settings.ToForm();
        form.IsAuthenticatorCodeRequired = isRequired;
        return form;
    }

    private static async Task AssertRefusedAsync(Refusal expected, Func<Task> call) =>
        Assert.Equal(expected, (await Assert.ThrowsAsync<RefusedException>(call)).Reason);

    private async Task<Install> SharedInstallAsync() => await InviteOmarAsync(postgres.SharedSession(), postgres.NewAdminBrowser());

    private async Task<Install> OwnInstallAsync()
    {
        HasanaSession server = HasanaServer.Start(postgres);
        CookieContainer adminBrowser = new();
        await server.Api<ISetupService>(adminBrowser).SetUpAsync(SetupTests.Form(), Ct);
        return await InviteOmarAsync(server, adminBrowser);
    }

    private async Task<Install> InviteOmarAsync(HasanaSession server, CookieContainer adminBrowser)
    {
        string email = $"omar.{postgres.NextUniqueId()}@alnoor.example";
        SentInvite sent = await server.Api<IInviteService>(adminBrowser).InviteAsync(InviteTests.Form(form => form.Email = email), Ct);
        CookieContainer omarBrowser = new();
        await server.Api<IInviteService>(omarBrowser).AcceptAsync(InviteTests.Accept(sent.Token), Ct);
        return new Install(server, email, adminBrowser, omarBrowser);
    }

    /// <summary>A set-up server, and the APIs as its workspace admin and Omar call them.</summary>
    private sealed class Install(HasanaSession server, string omarEmail, CookieContainer adminBrowser, CookieContainer omarBrowser) : IAsyncDisposable
    {
        public HasanaSession Server { get; } = server;

        public string OmarEmail { get; } = omarEmail;

        public CookieContainer AdminBrowser { get; } = adminBrowser;

        public CookieContainer OmarBrowser { get; } = omarBrowser;

        public IAuthenticatorCodeService OmarCodes { get; } = server.Api<IAuthenticatorCodeService>(omarBrowser);

        public IAuthenticatorCodeService AdminCodes { get; } = server.Api<IAuthenticatorCodeService>(adminBrowser);

        public IPersonLanguageService OmarLanguage { get; } = server.Api<IPersonLanguageService>(omarBrowser);

        public ISignInService OmarSession { get; } = server.Api<ISignInService>(omarBrowser);

        public IOrganisationSettingsService OmarSettings { get; } = server.Api<IOrganisationSettingsService>(omarBrowser);

        public IOrganisationSettingsService AdminSettings { get; } = server.Api<IOrganisationSettingsService>(adminBrowser);

        public ValueTask DisposeAsync() => Server.DisposeAsync();

        public PasswordSignIn OmarSignIn(string code = "") =>
            new() { Email = OmarEmail, Password = InviteTests.INVITED_PASSWORD, Code = code };

        /// <summary>The code an authenticator app holding <paramref name="secret" /> shows now.</summary>
        public string CodeFor(string secret) => new AuthenticatorSecret(secret).CodeAt(AuthenticatorSecret.StepAt(Server.Clock.GetUtcNow()));

        /// <summary>A code that matches <paramref name="secret" /> in no step near now.</summary>
        public string WrongCode(string secret) => new AuthenticatorSecret(secret).CodeAt(AuthenticatorSecret.StepAt(Server.Clock.GetUtcNow()) + 100);

        /// <summary>What Omar sends to add <paramref name="secret" />, with his current password.</summary>
        public AddAuthenticatorCodeForm AddForm(string secret, string code) =>
            new() { Secret = secret, Password = InviteTests.INVITED_PASSWORD, Code = code };

        /// <summary>Omar's session tries to add <paramref name="secret" /> with <paramref name="count" /> wrong passwords, each refused as wrong.</summary>
        public async Task FailPasswordsAsync(string secret, int count)
        {
            for (int attempt = 0; attempt < count; attempt++)
            {
                AddAuthenticatorCodeForm form = AddForm(secret, CodeFor(secret));
                form.Password = "not the right password";
                await AssertRefusedAsync(Refusal.WrongPassword, () => OmarCodes.AddAsync(form, Ct));
            }
        }

        /// <summary>The person signed in to <paramref name="browser" /> is held back, is asked for no password and is let through once they add a code.</summary>
        public async Task AssertAddsWithoutPasswordAsync(CookieContainer browser)
        {
            ISignInService signIn = Server.Api<ISignInService>(browser);
            IAuthenticatorCodeService codes = Server.Api<IAuthenticatorCodeService>(browser);
            Assert.True((await signIn.GetStateAsync(Ct)).ShouldAddAuthenticatorCode);
            Assert.False((await codes.GetStatusAsync(Ct)).IsPasswordAsked);
            AuthenticatorSetup setup = await codes.StartSetupAsync(Ct);

            await codes.AddAsync(new AddAuthenticatorCodeForm { Secret = setup.Secret, IsPasswordAsked = true, Code = CodeFor(setup.Secret) }, Ct);

            Assert.True((await codes.GetStatusAsync(Ct)).HasCode);
            Assert.False((await signIn.GetStateAsync(Ct)).ShouldAddAuthenticatorCode);
        }

        /// <summary>Omar sets up and adds a code, as with an authenticator app, and waits until the app shows the next one; its secret.</summary>
        public async Task<string> OmarAddsACodeAsync()
        {
            AuthenticatorSetup setup = await OmarCodes.StartSetupAsync(Ct);
            await OmarCodes.AddAsync(AddForm(setup.Secret, CodeFor(setup.Secret)), Ct);
            Server.Clock.Advance(TimeSpan.FromSeconds(31));
            return setup.Secret;
        }

        /// <summary>Omar's sign-in is tried with <paramref name="count" /> wrong codes, each refused as wrong.</summary>
        public async Task FailSignInsAsync(string secret, int count)
        {
            ISignInService signIn = Server.Api<ISignInService>(new CookieContainer());
            for (int attempt = 0; attempt < count; attempt++)
                await AssertRefusedAsync(Refusal.WrongAuthenticatorCode, () => signIn.SignInAsync(OmarSignIn(WrongCode(secret)), Ct));
        }

        /// <summary>Omar's right code is refused as too many attempts now and fourteen minutes on, and lets him in two minutes after that.</summary>
        public async Task AssertLockedForFifteenMinutesAsync(ISignInService signIn, string secret)
        {
            await AssertRefusedAsync(Refusal.TooManyAuthenticatorCodeAttempts, () => signIn.SignInAsync(OmarSignIn(CodeFor(secret)), Ct));
            Server.Clock.Advance(TimeSpan.FromMinutes(14));
            await AssertRefusedAsync(Refusal.TooManyAuthenticatorCodeAttempts, () => signIn.SignInAsync(OmarSignIn(CodeFor(secret)), Ct));
            Server.Clock.Advance(TimeSpan.FromMinutes(2));
            await signIn.SignInAsync(OmarSignIn(CodeFor(secret)), Ct);

            Assert.Equal("Omar Haddad", (await signIn.GetStateAsync(Ct)).Person?.Name);
        }

        public async Task AdminRequiresCodesAsync()
        {
            if (!(await AdminCodes.GetStatusAsync(Ct)).HasCode)
                await AdminAddsACodeAsync();

            OrganisationSettings settings = await AdminSettings.GetAsync(Ct);
            await AdminSettings.ChangeAsync(Form(settings, isRequired: true), Ct);
        }

        public async Task<string> AdminAddsACodeAsync()
        {
            AuthenticatorSetup setup = await AdminCodes.StartSetupAsync(Ct);
            await AdminCodes.AddAsync(new AddAuthenticatorCodeForm { Secret = setup.Secret, Password = SetupTests.PASSWORD, Code = CodeFor(setup.Secret) }, Ct);
            return setup.Secret;
        }
    }
}
