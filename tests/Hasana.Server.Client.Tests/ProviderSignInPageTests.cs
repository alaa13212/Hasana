using Bunit;
using Bunit.TestDoubles;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Server.Client.Pages;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class ProviderSignInPageTests : LocalisedContextBase
{
    private BunitNavigationManager Navigation => Services.GetRequiredService<BunitNavigationManager>();

    public ProviderSignInPageTests() =>
        Server.Answer<ISignInService, SignInState>(service => service.GetStateAsync(default),
            new SignInState(true, null, false, IsPasswordSignInOn: true, IsProviderConnected: true));

    [Theory]
    [InlineData("en", "Sign in with your organisation account")]
    [InlineData("ar", "تسجيل الدخول بحساب منظمتك")]
    public void With_a_provider_sign_in_offers_it_beside_the_password(string code, string offer)
    {
        UseLanguage(code);

        IRenderedComponent<SignInPage> page = Render<SignInPage>();

        Assert.Equal(offer, page.Find("#provider-sign-in").TextContent);
        Assert.NotEmpty(page.FindAll("form #password"));
    }

    [Fact]
    public void Signing_in_with_the_provider_sends_the_browser_to_it()
    {
        UseLanguage("en");
        IRenderedComponent<SignInPage> page = Render<SignInPage>();
        string hasanaAddress = Navigation.BaseUri;

        page.Find("#provider-sign-in").Click();

        Assert.Equal(hasanaAddress, Assert.Single(Server.Sent<ISignInService, ProviderSignInStart>(service => service.StartProviderSignInAsync(default!, default))).HasanaAddress);
        NavigationHistory sent = Assert.Single(Navigation.History);
        Assert.Equal(DefaultServerAnswers.PROVIDER_ADDRESS, sent.Uri);
        Assert.True(sent.Options.ForceLoad);
    }

    [Fact]
    public void Opening_sign_in_never_starts_the_provider_by_itself()
    {
        UseLanguage("en");

        Render<SignInPage>();

        Assert.Empty(Server.CallsTo<ISignInService>(service => service.StartProviderSignInAsync(default!, default)));
    }

    [Theory]
    [InlineData("en", "Hasana could not read the provider's settings at that issuer address. Check the address and try again.")]
    [InlineData("ar", "تعذّر على Hasana قراءة إعدادات المزوّد على عنوان المُصدِر هذا. تحقّق من العنوان وحاول مجددًا.")]
    public void A_provider_that_setup_goes_on_to_and_that_fails_leaves_the_sign_in_page_with_its_message_to_try_again(string code, string refusal)
    {
        UseLanguage(code);
        Server.Refuse<ISignInService>(service => service.StartProviderSignInAsync(default!, default), Refusal.ProviderUnreachable);
        SignInPage.GoToProvider(Navigation);

        IRenderedComponent<SignInPage> page = Render<SignInPage>();

        Assert.Equal(refusal, page.Find("[role=alert]").TextContent);
        Server.Answer<ISignInService, string>(service => service.StartProviderSignInAsync(default!, default), DefaultServerAnswers.PROVIDER_ADDRESS);
        page.Find("#provider-sign-in").Click();
        Assert.Equal(DefaultServerAnswers.PROVIDER_ADDRESS, Navigation.History.First().Uri);
    }

    [Fact]
    public void With_password_sign_in_off_only_the_provider_is_offered()
    {
        UseLanguage("en");
        Server.Answer<ISignInService, SignInState>(service => service.GetStateAsync(default),
            new SignInState(true, null, false, IsPasswordSignInOn: false, IsProviderConnected: true));

        IRenderedComponent<SignInPage> page = Render<SignInPage>();

        Assert.Empty(page.FindAll("form"));
        Assert.Contains("btn-primary", page.Find("#provider-sign-in").ClassName);
    }

    [Fact]
    public void Without_a_provider_only_the_password_is_offered()
    {
        UseLanguage("en");
        Server.Answer<ISignInService, SignInState>(service => service.GetStateAsync(default), new SignInState(true, null, false));

        IRenderedComponent<SignInPage> page = Render<SignInPage>();

        Assert.Empty(page.FindAll("#provider-sign-in"));
    }

    [Fact]
    public void Coming_back_from_the_provider_finishes_signing_in_and_goes_home()
    {
        UseLanguage("en");

        ComeBackFromTheProvider("?code=the-code&state=the-state");

        Render<ProviderCallbackPage>();

        Assert.Equal(new ProviderSignInFinish { Code = "the-code", State = "the-state" },
            Assert.Single(Server.Sent<ISignInService, ProviderSignInFinish>(service => service.FinishProviderSignInAsync(default!, default))));
        Assert.Equal(Home.ROUTE, Navigation.History.First().Uri);
    }

    [Theory]
    [InlineData("en", "Your email is not on one of this workspace's allowed domains.")]
    [InlineData("ar", "بريدك الإلكتروني ليس على أحد النطاقات المسموح بها في مساحة العمل هذه.")]
    public void A_refused_provider_sign_in_says_why_and_leads_back_to_sign_in(string code, string refusal)
    {
        UseLanguage(code);
        Server.Refuse<ISignInService>(service => service.FinishProviderSignInAsync(default!, default), Refusal.ProviderEmailNotAllowed);
        ComeBackFromTheProvider("?error=access_denied");

        IRenderedComponent<ProviderCallbackPage> page = Render<ProviderCallbackPage>();

        Assert.Equal("access_denied", Assert.Single(Server.Sent<ISignInService, ProviderSignInFinish>(service => service.FinishProviderSignInAsync(default!, default))).Error);
        Assert.Equal(refusal, page.Find("[role=alert]").TextContent);
        Assert.Equal(SignInPage.ROUTE, page.Find("#back-to-sign-in").GetAttribute("href"));
        Assert.Single(Navigation.History);
    }

    [Fact]
    public void An_admin_link_signs_in_once_asked_and_goes_home()
    {
        UseLanguage("en");
        IRenderedComponent<AdminSignInLinkPage> page = Render<AdminSignInLinkPage>(parameters => parameters.Add(link => link.Token, "the-token"));
        Assert.Empty(Server.CallsTo<ISignInService>(service => service.SignInWithAdminSignInLinkAsync(default!, default)));

        page.Find("#use-admin-sign-in-link").Click();

        Assert.Equal("the-token", Assert.Single(Server.Sent<ISignInService, OpenedAdminSignInLink>(service => service.SignInWithAdminSignInLinkAsync(default!, default))).Token);
        Assert.Equal(Home.ROUTE, Assert.Single(Navigation.History).Uri);
    }

    [Theory]
    [InlineData("en", "This link has been used or has expired. Run the admin-link command again for a new one.")]
    [InlineData("ar", "استُخدم هذا الرابط أو انتهت صلاحيته. شغّل الأمر admin-link مجددًا للحصول على رابط جديد.")]
    public void A_used_admin_link_says_so(string code, string refusal)
    {
        UseLanguage(code);
        Server.Refuse<ISignInService>(service => service.SignInWithAdminSignInLinkAsync(default!, default), Refusal.InvalidAdminSignInLink);
        IRenderedComponent<AdminSignInLinkPage> page = Render<AdminSignInLinkPage>(parameters => parameters.Add(link => link.Token, "used"));

        page.Find("#use-admin-sign-in-link").Click();

        Assert.Equal(refusal, page.Find("[role=alert]").TextContent);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void The_sign_in_pages_fit_a_phone(string code)
    {
        UseLanguage(code);

        AssertFitsAPhone(Render<SignInPage>());
        AssertFitsAPhone(Render<ProviderCallbackPage>());
        AssertFitsAPhone(Render<AdminSignInLinkPage>(parameters => parameters.Add(link => link.Token, "token")));
    }

    /// <summary>Opens the provider callback page with <paramref name="query" />, as the provider sends the browser back.</summary>
    private void ComeBackFromTheProvider(string query) => Navigation.NavigateTo(ProviderCallbackPage.ROUTE + query);
}
