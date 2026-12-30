using Bunit;
using Bunit.TestDoubles;
using Hasana.Application.PasswordResets;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class PasswordResetPageTests : LocalisedContextBase
{
    private const string TOKEN = "reset-token";

    public PasswordResetPageTests() =>
        Server.Answer<ISignInService, SignInState>(service => service.GetStateAsync(default), new SignInState(true, null, CanResetPassword: true));

    [Theory]
    [InlineData("en", "Forgot your password?")]
    [InlineData("ar", "هل نسيت كلمة المرور؟")]
    public void When_the_install_sends_email_sign_in_offers_a_password_reset(string code, string link)
    {
        UseLanguage(code);

        IRenderedComponent<SignInPage> page = Render<SignInPage>();

        Assert.Equal(link, page.Find($"a[href='{ForgotPasswordPage.ROUTE}']").TextContent);
    }

    [Theory]
    [InlineData("en", "Forgot your password? Ask a workspace admin for a link to choose a new one.")]
    [InlineData("ar", "هل نسيت كلمة المرور؟ اطلب من مسؤول مساحة العمل رابطًا لاختيار كلمة مرور جديدة.")]
    public void Without_email_both_pages_send_the_person_to_a_workspace_admin(string code, string said)
    {
        UseLanguage(code);
        Server.Answer<ISignInService, SignInState>(service => service.GetStateAsync(default), new SignInState(true, null, false));

        IRenderedComponent<SignInPage> signIn = Render<SignInPage>();
        IRenderedComponent<ForgotPasswordPage> forgot = Render<ForgotPasswordPage>();

        Assert.Empty(signIn.FindAll($"a[href='{ForgotPasswordPage.ROUTE}']"));
        Assert.Equal(said, signIn.Find("#forgot-ask-admin").TextContent);
        Assert.Equal(said, forgot.Find("#forgot-ask-admin").TextContent);
        Assert.Empty(forgot.FindAll("form"));
    }

    [Theory]
    [InlineData("en", "Reset your password", "Email me a link", "The link works for 60 minutes. If one was sent in the last 5 minutes, use that email instead.")]
    [InlineData("ar", "إعادة تعيين كلمة المرور", "أرسل لي رابطًا", "يعمل الرابط لمدة 60 دقيقة. إن كنا قد أرسلنا رابطًا خلال آخر 5 دقائق، فاستخدم تلك الرسالة.")]
    public void Asking_for_a_reset_link_sends_the_email_and_says_a_link_is_on_its_way(string code, string title, string submit, string sent)
    {
        UseLanguage(code);
        IRenderedComponent<ForgotPasswordPage> page = Render<ForgotPasswordPage>();
        Assert.Equal(title, page.Find("h1").TextContent);
        Assert.Equal(submit, page.Find("button[type=submit]").TextContent);

        page.Find("#email").Change("huda@alnoor.example");
        page.Find("form").Submit();

        Assert.Equal(["huda@alnoor.example"],
            Server.Sent<IPasswordResetService, PasswordResetRequest>(service => service.RequestAsync(default!, default)).Select(request => request.Email));
        Assert.Contains(sent, page.Find("#reset-link-sent").TextContent);
        Assert.Empty(page.FindAll("form"));
    }

    [Theory]
    [InlineData("en", "When you save it, your other browsers are signed out within 30 minutes. Your agents are disconnected and push messages stop in those browsers at once.")]
    [InlineData("ar", "عند حفظها يُسجَّل خروجك من متصفحاتك الأخرى خلال 30 دقيقة. ويُفصل وكلاؤك وتتوقف الإشعارات الفورية في تلك المتصفحات فورًا.")]
    public void The_page_of_the_link_says_what_a_new_password_ends(string code, string effects)
    {
        UseLanguage(code);

        Assert.Equal(effects, OpenLink().Find("#reset-effects").TextContent);
    }

    [Fact]
    public void A_new_password_from_the_link_is_sent_and_goes_home()
    {
        UseLanguage("en");
        IRenderedComponent<ResetPasswordPage> page = OpenLink();

        page.Find("#password").Change("a brand new passphrase");
        page.Find("form").Submit();

        PasswordResetForm sent = Assert.Single(Server.Sent<IPasswordResetService, PasswordResetForm>(service => service.ResetAsync(default!, default)));
        Assert.Equal((TOKEN, "a brand new passphrase"), (sent.Token, sent.Password));
        Assert.Equal(Home.ROUTE, Assert.Single(Services.GetRequiredService<BunitNavigationManager>().History).Uri);
    }

    [Theory]
    [InlineData("en", "This reset link does not work. It was used or expired, so ask for a new one.")]
    [InlineData("ar", "رابط إعادة التعيين هذا لا يعمل، فقد استُخدم أو انتهت صلاحيته. اطلب رابطًا جديدًا.")]
    public void A_used_or_expired_link_is_said_in_its_language(string code, string refusal)
    {
        UseLanguage(code);
        Server.Refuse<IPasswordResetService>(service => service.ResetAsync(default!, default), Refusal.InvalidPasswordResetLink);
        IRenderedComponent<ResetPasswordPage> page = OpenLink();

        page.Find("#password").Change("a brand new passphrase");
        page.Find("form").Submit();

        Assert.Equal(refusal, page.Find("[role=alert]").TextContent);
        Assert.Empty(Services.GetRequiredService<BunitNavigationManager>().History);
    }

    [Theory]
    [InlineData("en", "This reset link does not work. It was used or expired, so ask for a new one.", "Ask for a new link")]
    [InlineData("ar", "رابط إعادة التعيين هذا لا يعمل، فقد استُخدم أو انتهت صلاحيته. اطلب رابطًا جديدًا.", "اطلب رابطًا جديدًا")]
    public void A_dead_link_says_so_on_opening_with_the_way_to_a_new_one(string code, string refusal, string ask)
    {
        UseLanguage(code);
        Server.Refuse<IPasswordResetService>(service => service.OpenAsync(default!, default), Refusal.InvalidPasswordResetLink);

        IRenderedComponent<ResetPasswordPage> page = OpenLink();

        Assert.Equal(refusal, page.Find("[role=alert]").TextContent.Trim());
        Assert.Empty(page.FindAll("form"));
        Assert.Equal((ask, ForgotPasswordPage.ROUTE), (page.Find("#ask-new-link").TextContent, page.Find("#ask-new-link").GetAttribute("href")));
        AssertFitsAPhone(page);
    }

    [Fact]
    public void A_dead_link_leads_to_an_admin_without_email_and_to_changing_the_password_with_a_session()
    {
        UseLanguage("en");
        Server.Refuse<IPasswordResetService>(service => service.OpenAsync(default!, default), Refusal.InvalidPasswordResetLink);
        Server.Answer<ISignInService, SignInState>(service => service.GetStateAsync(default), new SignInState(true, null, false));
        Assert.Single(OpenLink().FindAll("#forgot-ask-admin"));

        Server.Answer<ISignInService, SignInState>(service => service.GetStateAsync(default), new SignInState(true, DefaultServerAnswers.ADMIN, true));

        IRenderedComponent<ResetPasswordPage> page = OpenLink();
        Assert.Equal(ChangePasswordPage.ROUTE, page.Find("#change-password").GetAttribute("href"));
        Assert.Equal(ForgotPasswordPage.ROUTE, page.Find("#ask-new-link").GetAttribute("href"));
        Server.Answer<ISignInService, SignInState>(service => service.GetStateAsync(default), new SignInState(true, DefaultServerAnswers.ADMIN, false));
        Assert.Single(OpenLink().FindAll("#forgot-ask-admin"));
    }

    [Theory]
    [InlineData("en", "Home")]
    [InlineData("ar", "الرئيسية")]
    public void Someone_with_a_session_asks_for_a_reset_link_too(string code, string home)
    {
        UseLanguage(code);
        Server.Answer<ISignInService, SignInState>(service => service.GetStateAsync(default), new SignInState(true, DefaultServerAnswers.ADMIN, true));

        IRenderedComponent<ForgotPasswordPage> page = Render<ForgotPasswordPage>();

        Assert.Empty(Services.GetRequiredService<BunitNavigationManager>().History);
        Assert.Equal((home, Home.ROUTE), (page.Find("#go-home").TextContent, page.Find("#go-home").GetAttribute("href")));
        page.Find("#email").Change("huda@alnoor.example");
        page.Find("form").Submit();
        Assert.Single(page.FindAll("#reset-link-sent"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Save password", "Password saved. Sign in with it and your authenticator code.")]
    [InlineData("ar", "حفظ كلمة المرور", "حُفظت كلمة المرور. سجّل الدخول بها وبرمز المصادقة.")]
    public void With_an_authenticator_code_the_saved_password_is_said_with_the_way_to_sign_in(string code, string submit, string saved)
    {
        UseLanguage(code);
        Server.Answer<IPasswordResetService, PasswordResetDetails>(service => service.OpenAsync(default!, default), new PasswordResetDetails(true));
        Server.Answer<IPasswordResetService, SavedPassword>(service => service.ResetAsync(default!, default), SavedPassword.ForSignInWithCode);
        IRenderedComponent<ResetPasswordPage> page = OpenLink();
        Assert.Equal(submit, page.Find("button[type=submit]").TextContent);

        page.Find("#password").Change("a brand new passphrase");
        page.Find("form").Submit();

        Assert.Equal(saved, page.Find("#password-saved").TextContent);
        Assert.Equal(SignInPage.ROUTE, page.Find("#sign-in").GetAttribute("href"));
        Assert.Empty(page.FindAll("form"));
        Assert.Empty(Services.GetRequiredService<BunitNavigationManager>().History);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Password sign-in is off. Sign in with your organisation account.")]
    [InlineData("ar", "تسجيل الدخول بكلمة المرور متوقف. سجّل الدخول بحساب منظمتك.")]
    public void With_password_sign_in_off_the_reset_pages_offer_the_provider_instead_of_a_password(string code, string notice)
    {
        UseLanguage(code);
        Server.Answer<ISignInService, SignInState>(service => service.GetStateAsync(default),
            new SignInState(true, null, true, IsPasswordSignInOn: false, IsProviderConnected: true));

        AssertOffersProviderOnly(Render<ForgotPasswordPage>(), notice);
        IRenderedComponent<ResetPasswordPage> link = OpenLink();
        AssertOffersProviderOnly(link, notice);
        Assert.Empty(link.FindAll($"a[href='{ForgotPasswordPage.ROUTE}']"));
    }

    [Theory]
    [InlineData("en", "Save password", "Your password is saved. Sign in with your organisation account to go on.")]
    [InlineData("ar", "حفظ كلمة المرور", "حُفظت كلمة مرورك. سجّل الدخول بحساب منظمتك للمتابعة.")]
    public void A_new_password_that_starts_no_session_is_said_to_be_saved_with_the_provider_beside_it(string code, string submit, string notice)
    {
        UseLanguage(code);
        Server.Answer<ISignInService, SignInState>(service => service.GetStateAsync(default), new SignInState(true, null, true, IsProviderConnected: true, IsPasswordForAdminsOnly: true));
        Server.Answer<IPasswordResetService, SavedPassword>(service => service.ResetAsync(default!, default), SavedPassword.ForProvider);
        IRenderedComponent<ResetPasswordPage> page = OpenLink();

        Assert.Equal(submit, page.Find("button[type=submit]").TextContent);
        AssertSendsToProviderOnceSaved(page, notice);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void The_password_reset_pages_fit_a_phone(string code)
    {
        UseLanguage(code);

        AssertFitsAPhone(Render<ForgotPasswordPage>());
        AssertFitsAPhone(OpenLink());
    }

    private static void AssertOffersProviderOnly<TPage>(IRenderedComponent<TPage> page, string notice) where TPage : IComponent
    {
        Assert.Equal(notice, page.Find("#password-sign-in-off").TextContent);
        Assert.Single(page.FindAll("#provider-sign-in"));
        Assert.Empty(page.FindAll("form"));
        AssertFitsAPhone(page);
    }

    private IRenderedComponent<ResetPasswordPage> OpenLink() =>
        Render<ResetPasswordPage>(parameters => parameters.Add(page => page.Token, TOKEN));
}
