using System.Net;
using Hasana.Application.PasswordChanges;
using Hasana.Application.PasswordResets;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.AuthenticatorCodes;
using Hasana.Domain.SignIn;

namespace Hasana.Server.Apis.Tests;

/// <summary>Omar changes the password he signs in with.</summary>
public sealed class PasswordChangeTests(PostgresContainer postgres) : OmarAccessTestsBase(postgres)
{
    [Fact]
    public async Task The_new_password_signs_in_this_browser_stays_signed_in_and_others_do_not()
    {
        CookieContainer other = new();
        await SignInAsync(other, SetupTests.PASSWORD);

        await ChangeAsync(SetupTests.PASSWORD, NEW_PASSWORD);

        Server.Clock.Advance(SessionRecheck.INTERVAL);
        Assert.Equal("Omar Salem", (await StateAsync(Omar.Browser)).Person?.Name);
        Assert.Null((await StateAsync(other)).Person);
        await TestWorkspace.AssertRefusedAsync(Refusal.WrongEmailOrPassword, () => SignInAsync(new CookieContainer(), SetupTests.PASSWORD));
        await SignInAsync(new CookieContainer(), NEW_PASSWORD);
    }

    [Fact]
    public async Task An_unused_reset_link_ends_with_the_password_it_was_for()
    {
        CopiedPasswordResetLink link = await CopyAsync(Huda, Omar.Id);

        await ChangeAsync(SetupTests.PASSWORD, NEW_PASSWORD);

        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidPasswordResetLink, () => ResetAsync(link.Token));
    }

    [Fact]
    public async Task A_wrong_current_password_and_a_short_new_one_change_nothing()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.WrongPassword, () => ChangeAsync("not the right password", NEW_PASSWORD));
        await TestWorkspace.AssertRefusedAsync(Refusal.WrongPassword, () => ChangeAsync(string.Empty, NEW_PASSWORD));
        await TestWorkspace.AssertRefusedAsync(Refusal.ShortPassword, () => ChangeAsync(SetupTests.PASSWORD, "short"));

        await SignInAsync(new CookieContainer(), SetupTests.PASSWORD);
    }

    [Fact]
    public async Task After_ten_wrong_passwords_the_right_one_waits_a_minute_here_and_at_sign_in_and_then_starts_the_count_again()
    {
        await FailAsync(WrongPasswordCount.MAX_WITHOUT_WAIT);

        await TestWorkspace.AssertRefusedAsync(Refusal.TooManySignInAttempts, () => ChangeAsync(SetupTests.PASSWORD, NEW_PASSWORD));
        await TestWorkspace.AssertRefusedAsync(Refusal.TooManySignInAttempts, () => SignInAsync(new CookieContainer(), SetupTests.PASSWORD));
        Server.Clock.Advance(WrongPasswordCount.WAIT);
        await ChangeAsync(SetupTests.PASSWORD, NEW_PASSWORD);
        await FailAsync(1);
        await ChangeAsync(NEW_PASSWORD, SetupTests.PASSWORD);
    }

    [Fact]
    public async Task Wrong_authenticator_codes_at_sign_in_do_not_stop_a_change_which_leaves_codes_locked()
    {
        AuthenticatorSecret secret = await AddCodeAsync(Omar.Browser);
        string wrong = secret.CodeAt(AuthenticatorSecret.StepAt(Server.Clock.GetUtcNow() - TimeSpan.FromDays(1)));
        for (int attempt = 0; attempt < 5; attempt++)
            await TestWorkspace.AssertRefusedAsync(Refusal.WrongAuthenticatorCode, () => SignInWithCodeAsync(SetupTests.PASSWORD, wrong));

        await ChangeAsync(SetupTests.PASSWORD, NEW_PASSWORD);

        await TestWorkspace.AssertRefusedAsync(Refusal.TooManyAuthenticatorCodeAttempts, () => SignInWithCodeAsync(NEW_PASSWORD, wrong));
    }

    [Fact]
    public async Task Wrong_current_passwords_do_not_lock_authenticator_codes_at_sign_in()
    {
        AuthenticatorSecret secret = await AddCodeAsync(Omar.Browser);
        await FailAsync(5);
        Server.Clock.Advance(TimeSpan.FromMinutes(1));

        await SignInWithCodeAsync(SetupTests.PASSWORD, secret.CodeAt(AuthenticatorSecret.StepAt(Server.Clock.GetUtcNow())));
    }

    [Fact]
    public async Task No_password_is_changed_while_password_sign_in_is_off()
    {
        await SignInProviderTests.ConnectAsync(Server, Workspace.Admin.Browser);
        await SignInProviderTests.TurnPasswordSignInOffAsync(Server, Workspace.Admin.Browser);

        await TestWorkspace.AssertRefusedAsync(Refusal.PasswordSignInOff, () => ChangeAsync(SetupTests.PASSWORD, NEW_PASSWORD));
    }

    private async Task FailAsync(int count)
    {
        for (int attempt = 0; attempt < count; attempt++)
            await TestWorkspace.AssertRefusedAsync(Refusal.WrongPassword, () => ChangeAsync("not the right password", NEW_PASSWORD));
    }

    private Task ChangeAsync(string current, string next) =>
        Server.Api<IPasswordChangeService>(Omar.Browser).ChangeAsync(new PasswordChangeForm { CurrentPassword = current, Password = next }, Ct);

    private Task SignInAsync(CookieContainer browser, string password) =>
        Server.Api<ISignInService>(browser).SignInAsync(new PasswordSignIn { Email = Omar.Email, Password = password }, Ct);

    private Task SignInWithCodeAsync(string password, string code) =>
        Server.Api<ISignInService>(new CookieContainer()).SignInAsync(new PasswordSignIn { Email = Omar.Email, Password = password, Code = code }, Ct);

    private Task<SignInState> StateAsync(CookieContainer browser) => Server.Api<ISignInService>(browser).GetStateAsync(Ct);
}
