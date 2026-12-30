using System.Net;
using Hasana.Application.PasswordChanges;
using Hasana.Application.PasswordResets;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;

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
        CopiedPasswordResetLink link = await Server.Api<IPasswordResetService>(Workspace.Admin.Browser).CopyLinkAsync(Omar.Id, Ct);

        await ChangeAsync(SetupTests.PASSWORD, NEW_PASSWORD);

        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidPasswordResetLink,
            () => Server.Api<IPasswordResetService>(new CookieContainer()).ResetAsync(new PasswordResetForm { Token = link.Token, Password = NEW_PASSWORD }, Ct));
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
    public async Task Wrong_passwords_stay_counted_when_a_right_one_comes_between()
    {
        await FailAsync(4);
        await ChangeAsync(SetupTests.PASSWORD, NEW_PASSWORD);

        await FailAsync(1);

        await TestWorkspace.AssertRefusedAsync(Refusal.TooManyPasswordAttempts, () => ChangeAsync(NEW_PASSWORD, SetupTests.PASSWORD));
        Server.Clock.Advance(TimeSpan.FromMinutes(16));
        await ChangeAsync(NEW_PASSWORD, SetupTests.PASSWORD);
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

    private Task<SignInState> StateAsync(CookieContainer browser) => Server.Api<ISignInService>(browser).GetStateAsync(Ct);
}
