using AngleSharp.Dom;
using Bunit;
using Bunit.TestDoubles;
using Hasana.Application.AuthenticatorCodes;
using Hasana.Application.Refusals;
using Hasana.Server.Client.Pages;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class AuthenticatorCodePageTests : LocalisedContextBase
{

    [Theory]
    [InlineData("en", "Authenticator code", "You have no authenticator code.", "Set up an authenticator code")]
    [InlineData("ar", "رمز المصادقة", "ليس لديك رمز مصادقة.", "إعداد رمز مصادقة")]
    public void The_page_speaks_its_language(string code, string title, string status, string start)
    {
        UseLanguage(code);

        IRenderedComponent<AuthenticatorCodePage> page = Render<AuthenticatorCodePage>();

        Assert.Equal(title, page.Find("h1").TextContent);
        Assert.Equal(status, page.Find("#authenticator-status").TextContent);
        Assert.Equal(start, page.Find("#start-setup").TextContent);
    }

    [Fact]
    public void Setting_up_shows_the_secret_and_adding_sends_it_with_the_code_the_app_shows()
    {
        UseLanguage("en");
        IRenderedComponent<AuthenticatorCodePage> page = Render<AuthenticatorCodePage>();

        page.Find("#start-setup").Click();
        Assert.Equal(DefaultServerAnswers.AUTHENTICATOR_SETUP.Secret, page.Find("#setup-secret").TextContent);
        Assert.Equal(DefaultServerAnswers.AUTHENTICATOR_SETUP.Address, page.Find("#setup-address").GetAttribute("href"));
        page.Find("#add-password").Change("correct horse battery staple");
        page.Find("#add-code").Change(" 123456 ");
        page.Find("form").Submit();

        AddAuthenticatorCodeForm sent = Assert.Single(Server.Sent<IAuthenticatorCodeService, AddAuthenticatorCodeForm>(service => service.AddAsync(default!, default)));
        Assert.Equal((DefaultServerAnswers.AUTHENTICATOR_SETUP.Secret, "correct horse battery staple", "123456"), (sent.Secret, sent.Password, sent.Code.Trim()));
    }

    [Theory]
    [InlineData("en", "QR code of the secret for your authenticator app")]
    [InlineData("ar", "رمز QR للسر، لتطبيق المصادقة")]
    public void Setting_up_shows_a_QR_code_to_scan(string code, string label)
    {
        UseLanguage(code);
        IRenderedComponent<AuthenticatorCodePage> page = Render<AuthenticatorCodePage>();

        page.Find("#start-setup").Click();

        IElement drawn = page.Find("#setup-qr");
        Assert.Equal(("img", label, "0 0 2 2"), (drawn.GetAttribute("role"), drawn.GetAttribute("aria-label"), drawn.GetAttribute("viewBox")));
        Assert.Equal(DefaultServerAnswers.AUTHENTICATOR_SETUP.QrCode.Path, page.Find("#setup-qr path").GetAttribute("d"));
    }

    [Fact]
    public void A_code_the_server_refuses_is_said_and_nothing_changes()
    {
        UseLanguage("en");
        Server.Refuse<IAuthenticatorCodeService>(service => service.AddAsync(default!, default), Refusal.WrongAuthenticatorCode);
        IRenderedComponent<AuthenticatorCodePage> page = Render<AuthenticatorCodePage>();
        page.Find("#start-setup").Click();

        page.Find("#add-password").Change("correct horse battery staple");
        page.Find("#add-code").Change("000000");
        page.Find("form").Submit();

        Assert.Equal("That code is not right, or was already used. Wait for the next one and try again.", page.Find("[role=alert]").TextContent);
        Assert.Empty(Services.GetRequiredService<BunitNavigationManager>().History);
    }

    [Theory]
    [InlineData("en", "Password", Refusal.WrongPassword, "That is not your current password.")]
    [InlineData("ar", "كلمة المرور", Refusal.WrongPassword, "كلمة المرور هذه ليست كلمة مرورك الحالية.")]
    [InlineData("en", "Password", Refusal.TooManyPasswordAttempts, "Too many wrong passwords. Wait 15 minutes, then try again.")]
    [InlineData("ar", "كلمة المرور", Refusal.TooManyPasswordAttempts, "أخطأت في إدخال كلمة المرور مرات كثيرة. انتظر 15 دقيقة ثم حاول مرة أخرى.")]
    public void Adding_asks_for_the_current_password_and_says_when_it_is_refused(string code, string label, Refusal refusal, string said)
    {
        UseLanguage(code);
        Server.Refuse<IAuthenticatorCodeService>(service => service.AddAsync(default!, default), refusal);
        IRenderedComponent<AuthenticatorCodePage> page = Render<AuthenticatorCodePage>();
        page.Find("#start-setup").Click();

        Assert.Equal(label, page.Find("label[for=add-password]").TextContent);
        Assert.Equal(("password", "current-password"), (page.Find("#add-password").GetAttribute("type"), page.Find("#add-password").GetAttribute("autocomplete")));
        page.Find("#add-password").Change("not the right password");
        page.Find("#add-code").Change("123456");
        page.Find("form").Submit();

        Assert.Equal(said, page.Find("[role=alert]").TextContent);
        Assert.Equal(refusal == Refusal.WrongPassword, page.Find("[role=alert]").Id == page.Find("#add-password").GetAttribute("aria-describedby"));
    }

    [Fact]
    public void A_blank_password_is_said_beside_its_field_and_nothing_is_sent()
    {
        UseLanguage("en");
        IRenderedComponent<AuthenticatorCodePage> page = Render<AuthenticatorCodePage>();
        page.Find("#start-setup").Click();

        page.Find("#add-code").Change("123456");
        page.Find("form").Submit();

        Assert.Equal("That is not your current password.", page.Find($"#{page.Find("#add-password").GetAttribute("aria-describedby")}").TextContent);
        Assert.Empty(Server.CallsTo<IAuthenticatorCodeService>(service => service.AddAsync(default!, default)));
    }

    [Theory]
    [InlineData("en", "Scan the QR code with your authenticator app, or add the secret below to it, then type the code it shows.")]
    [InlineData("ar", "امسح رمز QR بتطبيق المصادقة، أو أضف إليه السر أدناه، ثم اكتب الرمز الذي يعرضه.")]
    public void A_session_started_without_a_password_is_asked_only_for_the_code(string code, string steps)
    {
        UseLanguage(code);
        Server.Answer<IAuthenticatorCodeService, AuthenticatorCodeStatus>(service => service.GetStatusAsync(default),
            new AuthenticatorCodeStatus(true, false, true, false));
        IRenderedComponent<AuthenticatorCodePage> page = Render<AuthenticatorCodePage>();
        page.Find("#start-setup").Click();

        Assert.Equal(steps, page.Find("#setup-steps").TextContent);
        Assert.Empty(page.FindAll("#add-password"));
        AssertFitsAPhone(page);
        page.Find("#add-code").Change("123456");
        page.Find("form").Submit();

        Assert.Equal("123456", Assert.Single(Server.Sent<IAuthenticatorCodeService, AddAuthenticatorCodeForm>(service => service.AddAsync(default!, default))).Code);
    }

    [Fact]
    public void A_member_with_a_code_removes_it_with_a_current_one()
    {
        UseLanguage("en");
        Server.Answer<IAuthenticatorCodeService, AuthenticatorCodeStatus>(service => service.GetStatusAsync(default),
            new AuthenticatorCodeStatus(true, true, false, true));
        IRenderedComponent<AuthenticatorCodePage> page = Render<AuthenticatorCodePage>();

        Assert.Equal("Sign-in asks for a code from your authenticator app.", page.Find("#authenticator-status").TextContent);
        Assert.Empty(page.FindAll("#start-setup"));
        page.Find("#remove-code").Change("654321");
        page.Find("form").Submit();

        Assert.Equal("654321", Assert.Single(Server.Sent<IAuthenticatorCodeService, RemoveAuthenticatorCodeForm>(service => service.RemoveAsync(default!, default))).Code);
    }

    [Theory]
    [InlineData("en", "You signed in with an admin link, so you can remove it without giving a code. The change list shows that you removed it.")]
    [InlineData("ar", "سجّلت الدخول برابط المسؤول، لذا يمكنك إزالته دون إدخال رمز. وسيظهر في سجل التغييرات أنك أزلته.")]
    public void An_admin_signed_in_with_an_admin_link_removes_their_code_without_giving_it(string code, string said)
    {
        UseLanguage(code);
        Server.Answer<IAuthenticatorCodeService, AuthenticatorCodeStatus>(service => service.GetStatusAsync(default),
            new AuthenticatorCodeStatus(true, true, false, false) { IsCodeAsked = false });
        IRenderedComponent<AuthenticatorCodePage> page = Render<AuthenticatorCodePage>();

        Assert.Equal(said, page.Find("#remove-without-code").TextContent);
        Assert.Empty(page.FindAll("#remove-code"));
        page.Find("form").Submit();

        Assert.Empty(Assert.Single(Server.Sent<IAuthenticatorCodeService, RemoveAuthenticatorCodeForm>(service => service.RemoveAsync(default!, default))).Code);
    }

    [Theory]
    [InlineData("en", false, "#add-effects", "When you add the authenticator code, your other browsers are signed out within 30 minutes. Your agents are disconnected and push messages stop in those browsers at once.")]
    [InlineData("ar", false, "#add-effects", "عند إضافة رمز المصادقة يُسجَّل خروجك من متصفحاتك الأخرى خلال 30 دقيقة. ويُفصل وكلاؤك وتتوقف الإشعارات الفورية في تلك المتصفحات فورًا.")]
    [InlineData("en", true, "#remove-effects", "When you remove the authenticator code, your other browsers are signed out within 30 minutes. Your agents are disconnected and push messages stop in those browsers at once.")]
    [InlineData("ar", true, "#remove-effects", "عند إزالة رمز المصادقة يُسجَّل خروجك من متصفحاتك الأخرى خلال 30 دقيقة. ويُفصل وكلاؤك وتتوقف الإشعارات الفورية في تلك المتصفحات فورًا.")]
    public void The_page_says_what_adding_or_removing_a_code_ends_before_it_is_done(string code, bool hasCode, string place, string effects)
    {
        UseLanguage(code);
        Server.Answer<IAuthenticatorCodeService, AuthenticatorCodeStatus>(service => service.GetStatusAsync(default),
            new AuthenticatorCodeStatus(true, hasCode, false, true));
        IRenderedComponent<AuthenticatorCodePage> page = Render<AuthenticatorCodePage>();
        if (!hasCode)
            page.Find("#start-setup").Click();

        Assert.Equal(effects, page.Find(place).TextContent);
        AssertFitsAPhone(page);
    }

    [Fact]
    public void A_required_code_says_the_member_must_add_one_and_adding_it_goes_home()
    {
        UseLanguage("en");
        Server.Answer<IAuthenticatorCodeService, AuthenticatorCodeStatus>(service => service.GetStatusAsync(default),
            new AuthenticatorCodeStatus(true, false, true, true));
        IRenderedComponent<AuthenticatorCodePage> page = Render<AuthenticatorCodePage>();

        Assert.Equal("Your workspace admin requires an authenticator code. Add one to continue.", page.Find("#authenticator-required").TextContent);
        page.Find("#start-setup").Click();
        page.Find("#add-password").Change("correct horse battery staple");
        page.Find("#add-code").Change("123456");
        page.Find("form").Submit();

        NavigationHistory visit = Assert.Single(Services.GetRequiredService<BunitNavigationManager>().History);
        Assert.Equal((Home.ROUTE, true), (visit.Uri, visit.Options.ForceLoad));
    }

    [Fact]
    public void Without_a_password_account_there_is_nothing_to_set_up()
    {
        UseLanguage("en");
        Server.Answer<IAuthenticatorCodeService, AuthenticatorCodeStatus>(service => service.GetStatusAsync(default),
            new AuthenticatorCodeStatus(false, false, false, false));

        IRenderedComponent<AuthenticatorCodePage> page = Render<AuthenticatorCodePage>();

        Assert.Equal("Authenticator codes protect password accounts, and you have none.", page.Find("#authenticator-status").TextContent);
        Assert.Empty(page.FindAll("#start-setup"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void The_page_fits_a_phone(string code)
    {
        UseLanguage(code);
        IRenderedComponent<AuthenticatorCodePage> page = Render<AuthenticatorCodePage>();
        page.Find("#start-setup").Click();

        AssertFitsAPhone(page);
    }
}
