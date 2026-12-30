using Bunit;
using Hasana.Application.AuthenticatorCodes;
using Hasana.Application.PasswordChanges;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Server.Client.Pages;

namespace Hasana.Server.Client.Tests;

public sealed class ChangePasswordPageTests : LocalisedContextBase
{
    private const string CURRENT = "correct horse battery staple";
    private const string NEXT = "a brand new passphrase";

    [Theory]
    [InlineData("en", "Change password", "Current password", "New password", "Your password is changed. Use the new one from now on.")]
    [InlineData("ar", "تغيير كلمة المرور", "كلمة المرور الحالية", "كلمة المرور الجديدة", "تغيّرت كلمة مرورك. استخدم الجديدة من الآن فصاعدًا.")]
    public void Changing_sends_both_passwords_empties_the_fields_and_says_it_is_done(string code, string title, string current, string next, string done)
    {
        UseLanguage(code);
        IRenderedComponent<ChangePasswordPage> page = Render<ChangePasswordPage>();
        Assert.Equal(title, page.Find("h1").TextContent);
        Assert.Equal((current, next), (page.Find("label[for=current-password]").TextContent, page.Find("label[for=new-password]").TextContent));
        Assert.Equal(("current-password", "new-password"), (page.Find("#current-password").GetAttribute("autocomplete"), page.Find("#new-password").GetAttribute("autocomplete")));

        Change(page);

        PasswordChangeForm sent = Assert.Single(Server.Sent<IPasswordChangeService, PasswordChangeForm>(service => service.ChangeAsync(default!, default)));
        Assert.Equal((CURRENT, NEXT), (sent.CurrentPassword, sent.Password));
        Assert.Equal(done, page.Find("#password-changed").TextContent);
        Assert.Equal((string.Empty, string.Empty), (page.Find("#current-password").GetAttribute("value") ?? string.Empty, page.Find("#new-password").GetAttribute("value") ?? string.Empty));
        AssertFitsAPhone(page);
    }

    [Fact]
    public void A_wrong_current_password_is_said_beside_its_field()
    {
        UseLanguage("en");
        Server.Refuse<IPasswordChangeService>(service => service.ChangeAsync(default!, default), Refusal.WrongPassword);
        IRenderedComponent<ChangePasswordPage> page = Render<ChangePasswordPage>();

        Change(page);

        Assert.Equal("That is not your current password.", page.Find("[role=alert]").TextContent);
        Assert.Equal(page.Find("[role=alert]").Id, page.Find("#current-password").GetAttribute("aria-describedby"));
        Assert.Empty(page.FindAll("#password-changed"));
    }

    [Theory]
    [InlineData("en", false, "You have no Hasana password. You sign in with your organisation account.")]
    [InlineData("ar", false, "ليست لديك كلمة مرور في Hasana. تسجّل الدخول بحساب منظمتك.")]
    [InlineData("en", true, "Password sign-in is off, so your password is not used. You sign in with your organisation account.")]
    [InlineData("ar", true, "تسجيل الدخول بكلمة المرور متوقف، لذا لا تُستخدم كلمة مرورك. تسجّل الدخول بحساب منظمتك.")]
    public void Someone_whose_password_does_not_sign_them_in_is_told_so_and_asked_nothing(string code, bool hasPasswordAccount, string said)
    {
        UseLanguage(code);
        Server.Answer<IAuthenticatorCodeService, AuthenticatorCodeStatus>(service => service.GetStatusAsync(default), new AuthenticatorCodeStatus(hasPasswordAccount, false, false, false));
        Server.Answer<ISignInService, SignInState>(service => service.GetStateAsync(default), new SignInState(true, DefaultServerAnswers.ADMIN, false, IsPasswordSignInOn: false, IsProviderConnected: true));

        IRenderedComponent<ChangePasswordPage> page = Render<ChangePasswordPage>();

        Assert.Equal(said, page.Find("#no-password").TextContent);
        Assert.Empty(page.FindAll("form"));
    }

    [Theory]
    [InlineData("en", "You have no Hasana password, and no sign-in provider is connected. Ask a workspace admin for a new invite to set one.")]
    [InlineData("ar", "ليست لديك كلمة مرور في Hasana، ولا يوجد مزوّد متصل لتسجيل الدخول. اطلب من مسؤول مساحة العمل دعوة جديدة لتعيّن كلمة مرور.")]
    public void Someone_without_a_password_or_a_connected_provider_is_told_to_ask_for_an_invite(string code, string said)
    {
        UseLanguage(code);
        Server.Answer<IAuthenticatorCodeService, AuthenticatorCodeStatus>(service => service.GetStatusAsync(default), new AuthenticatorCodeStatus(false, false, false, false));
        Server.Answer<ISignInService, SignInState>(service => service.GetStateAsync(default), new SignInState(true, DefaultServerAnswers.ADMIN, false));

        IRenderedComponent<ChangePasswordPage> page = Render<ChangePasswordPage>();

        Assert.Equal(said, page.Find("#no-password").TextContent);
        Assert.Empty(page.FindAll("form"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Your workspace's teams and roles come from your organisation account, so only workspace admins can sign in with a password. You sign in with your organisation account.")]
    [InlineData("ar", "فرق مساحة عملك وأدوارها تأتي من حساب منظمتك، لذا لا يستطيع تسجيل الدخول بكلمة المرور إلا مسؤولو مساحة العمل. تسجّل الدخول بحساب منظمتك.")]
    public void Where_only_admins_sign_in_with_a_password_a_member_is_told_so_and_an_admin_may_change_theirs(string code, string said)
    {
        UseLanguage(code);
        AnswerPasswordForAdminsOnly(DefaultServerAnswers.ADMIN with { IsWorkspaceAdmin = false });

        IRenderedComponent<ChangePasswordPage> members = Render<ChangePasswordPage>();

        Assert.Equal(said, members.Find("#no-password").TextContent);
        Assert.Empty(members.FindAll("form"));
        AnswerPasswordForAdminsOnly(DefaultServerAnswers.ADMIN);
        Assert.Single(Render<ChangePasswordPage>().FindAll("form"));
    }

    private void AnswerPasswordForAdminsOnly(SignedInPerson person) =>
        Server.Answer<ISignInService, SignInState>(service => service.GetStateAsync(default), new SignInState(true, person, false, IsProviderConnected: true, IsPasswordForAdminsOnly: true));

    private static void Change(IRenderedComponent<ChangePasswordPage> page)
    {
        page.Find("#current-password").Change(CURRENT);
        page.Find("#new-password").Change(NEXT);
        page.Find("form").Submit();
    }
}
