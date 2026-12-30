using Bunit;
using Bunit.TestDoubles;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Layout;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class SignInPageTests : LocalisedContextBase
{
    public SignInPageTests() =>
        Server.Answer<ISignInService, SignInState>(service => service.GetStateAsync(default), new SignInState(true, null, false));

    [Theory]
    [InlineData("en", "Sign in", "Email", "Password")]
    [InlineData("ar", "تسجيل الدخول", "البريد الإلكتروني", "كلمة المرور")]
    public void Sign_in_speaks_its_language(string code, string title, string email, string password)
    {
        UseLanguage(code);

        IRenderedComponent<SignInPage> page = Render<SignInPage>();

        Assert.Equal(title, page.Find("h1").TextContent);
        Assert.Equal(email, page.Find("label[for=email]").TextContent);
        Assert.Equal(password, page.Find("label[for=password]").TextContent);
        Assert.Equal(title, page.Find("button[type=submit]").TextContent);
    }

    [Fact]
    public void Signing_in_sends_the_email_and_password_and_goes_home()
    {
        UseLanguage("en");
        IRenderedComponent<SignInPage> page = Render<SignInPage>();

        page.Find("#email").Change("huda@alnoor.example");
        page.Find("#password").Change("correct horse battery staple");
        page.Find("form").Submit();

        Assert.Equal(
            new PasswordSignIn { Email = "huda@alnoor.example", Password = "correct horse battery staple" },
            Assert.Single(Server.Sent<ISignInService, PasswordSignIn>(service => service.SignInAsync(default!, default))));
        Assert.Equal(Home.ROUTE, Assert.Single(Services.GetRequiredService<BunitNavigationManager>().History).Uri);
    }

    [Theory]
    [InlineData("en", "That email and password don't match an account.")]
    [InlineData("ar", "لا يطابق البريد الإلكتروني وكلمة المرور أي حساب.")]
    public void A_wrong_email_or_password_is_said_in_its_language(string code, string refusal)
    {
        UseLanguage(code);
        Server.Refuse<ISignInService>(service => service.SignInAsync(default!, default), Refusal.WrongEmailOrPassword);
        IRenderedComponent<SignInPage> page = Render<SignInPage>();
        page.Find("#email").Change("huda@alnoor.example");
        page.Find("#password").Change("not the right password");

        page.Find("form").Submit();

        Assert.Equal(refusal, page.Find("[role=alert]").TextContent);
        Assert.Empty(Services.GetRequiredService<BunitNavigationManager>().History);
    }

    [Theory]
    [InlineData("en", "Too many wrong passwords for this email. Wait one minute, then try again.")]
    [InlineData("ar", "أُدخلت كلمات مرور خاطئة كثيرة لهذا البريد الإلكتروني. انتظر دقيقة واحدة ثم حاول مرة أخرى.")]
    public void After_too_many_wrong_passwords_the_page_says_how_long_to_wait(string code, string refusal)
    {
        UseLanguage(code);
        Server.Refuse<ISignInService>(service => service.SignInAsync(default!, default), Refusal.TooManySignInAttempts);
        IRenderedComponent<SignInPage> page = Render<SignInPage>();
        page.Find("#email").Change("huda@alnoor.example");
        page.Find("#password").Change("not the right password");

        page.Find("form").Submit();

        Assert.Equal(refusal, page.Find("[role=alert]").TextContent);
    }

    [Theory]
    [InlineData("en", "Enter your email.", "Enter your password.")]
    [InlineData("ar", "أدخل بريدك الإلكتروني.", "أدخل كلمة مرورك.")]
    public void An_empty_email_and_password_are_marked_at_their_fields_and_not_sent(string code, string email, string password)
    {
        UseLanguage(code);
        IRenderedComponent<SignInPage> page = Render<SignInPage>();

        page.Find("form").Submit();

        Assert.Equal((email, password), (page.Find("#email-refusal").TextContent.Trim(), page.Find("#password-refusal").TextContent.Trim()));
        Assert.Empty(Server.CallsTo<ISignInService>(service => service.SignInAsync(default!, default)));
    }

    [Fact]
    public void The_page_opens_with_the_email_in_focus()
    {
        UseLanguage("en");

        Render<SignInPage>();

        Assert.Equal(["email"], ((StubBrowserElements)Services.GetRequiredService<IBrowserElements>()).Focused);
    }

    [Theory]
    [InlineData("/projects/1?task=1", "/projects/1?task=1")]
    [InlineData("https://elsewhere.example/", Home.ROUTE)]
    [InlineData("//elsewhere.example/", Home.ROUTE)]
    public void Signing_in_opens_the_page_asked_for_when_it_is_inside_Hasana(string asked, string opened)
    {
        UseLanguage("en");
        BunitNavigationManager navigation = Services.GetRequiredService<BunitNavigationManager>();
        navigation.NavigateTo($"{SignInPage.ROUTE}?return-to={Uri.EscapeDataString(asked)}");
        IRenderedComponent<SignInPage> page = Render<SignInPage>();

        page.Find("#email").Change("huda@alnoor.example");
        page.Find("#password").Change("correct horse battery staple");
        page.Find("form").Submit();

        Assert.Equal(opened, navigation.History.First().Uri);
    }

    [Fact]
    public void An_account_with_a_code_is_asked_for_it_and_signs_in_once_it_is_sent()
    {
        UseLanguage("en");
        Server.Refuse<ISignInService>(service => service.SignInAsync(default!, default), Refusal.AuthenticatorCodeRequired);
        IRenderedComponent<SignInPage> page = Render<SignInPage>();
        Assert.Empty(page.FindAll("#code"));
        page.Find("#email").Change("omar@alnoor.example");
        page.Find("#password").Change("a long and memorable passphrase");

        page.Find("form").Submit();

        Assert.Equal("Authenticator code", page.Find("label[for=code]").TextContent);
        Assert.Equal("Enter the code your authenticator app shows.", page.Find("[role=alert]").TextContent);
        Server.Answer<ISignInService>(service => service.SignInAsync(default!, default));
        page.Find("#code").Change("123456");
        page.Find("form").Submit();
        Assert.Equal("123456", Server.Sent<ISignInService, PasswordSignIn>(service => service.SignInAsync(default!, default)).Last().Code);
        Assert.Equal(Home.ROUTE, Assert.Single(Services.GetRequiredService<BunitNavigationManager>().History).Uri);
    }

    [Fact]
    public void On_a_fresh_install_sign_in_goes_to_the_Setup_page()
    {
        UseLanguage("en");
        Server.Answer<ISignInService, SignInState>(service => service.GetStateAsync(default), new SignInState(false, null, false));

        Render<SignInPage>();

        Assert.EndsWith("/setup", Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public void With_a_session_sign_in_goes_home()
    {
        UseLanguage("en");
        Server.Answer<ISignInService, SignInState>(service => service.GetStateAsync(default), new SignInState(true, DefaultServerAnswers.ADMIN, false));

        Render<SignInPage>();

        Assert.Equal(Home.ROUTE, Assert.Single(Services.GetRequiredService<BunitNavigationManager>().History).Uri);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Sign_in_fits_a_phone(string code)
    {
        UseLanguage(code);

        AssertFitsAPhone(Render<SignInPage>());
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void The_sign_in_and_setup_frame_fits_a_phone_and_offers_the_languages(string code)
    {
        UseLanguage(code);

        IRenderedComponent<EntryLayout> frame = Render<EntryLayout>(parameters => parameters
            .Add(layout => layout.Body, (RenderFragment)(body => body.AddContent(0, "page"))));

        Assert.Contains("page", frame.Markup);
        Assert.NotEmpty(frame.FindAll("select option"));
        AssertFitsAPhone(frame);
    }
}
