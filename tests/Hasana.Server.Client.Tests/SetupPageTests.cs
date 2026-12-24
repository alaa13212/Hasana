using AngleSharp.Dom;
using Bunit;
using Bunit.TestDoubles;
using Hasana.Application.Refusals;
using Hasana.Application.Setup;
using Hasana.Application.SignIn;
using Hasana.Domain.Localisation;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class SetupPageTests : LocalisedContextBase
{
    private const string BROWSER_TIME_ZONE = "Asia/Riyadh";

    private BunitNavigationManager Navigation => Services.GetRequiredService<BunitNavigationManager>();

    public SetupPageTests()
    {
        FakeTimeProvider browserClock = new();
        browserClock.SetLocalTimeZone(TimeZoneInfo.FindSystemTimeZoneById(BROWSER_TIME_ZONE));
        Services.AddSingleton<TimeProvider>(browserClock);
        Server.Answer<ISignInService, SignInState>(service => service.GetStateAsync(default),
            () => new SignInState(Server.CallsTo<ISetupService>(service => service.SetUpAsync(default!, default)).Any(), null, false, IsProviderConnected: true));
    }

    [Theory]
    [InlineData("en", "Set up Hasana", "Organisation name", "Sunday", "At least 14 characters.")]
    [InlineData("ar", "إعداد Hasana", "اسم المنظمة", "الأحد", "14 حرفًا على الأقل.")]
    public void Setup_asks_its_questions_in_its_language(string code, string title, string organisationName, string sunday, string passwordHint)
    {
        UseLanguage(code);

        IRenderedComponent<SetupPage> page = Render<SetupPage>();

        Assert.Equal(title, page.Find("h1").TextContent);
        Assert.Equal(organisationName, page.Find("label[for=organisation-name]").TextContent);
        Assert.Equal(sunday, page.Find("#work-week-Sunday").ParentElement!.TextContent.Trim());
        Assert.Equal(passwordHint, page.Find("#password-hint").TextContent);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Setup_starts_with_the_browser_time_zone_a_Sunday_to_Thursday_week_and_the_interface_language(string code)
    {
        Language language = UseLanguage(code);

        IRenderedComponent<SetupPage> page = Render<SetupPage>();

        Assert.Equal(BROWSER_TIME_ZONE, page.Find("#time-zone").GetAttribute("value"));
        Assert.Equal(
            ["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday"],
            page.FindAll("input[type=checkbox][checked]").Select(day => day.Id!["work-week-".Length..]));
        IElement languages = page.Find("select#default-language");
        Assert.Equal(language.NativeName, languages.QuerySelector($"option[value='{languages.GetAttribute("value")}']")!.TextContent);
    }

    [Fact]
    public void Setting_up_sends_the_answers_and_goes_home()
    {
        UseLanguage("ar");
        IRenderedComponent<SetupPage> page = Render<SetupPage>();

        page.Find("#organisation-name").Change("استوديو النور");
        page.Find("#work-week-Thursday").Change(false);
        page.Find("#work-week-Saturday").Change(true);
        page.Find("#admin-name").Change("هدى الحربي");
        page.Find("#admin-email").Change("huda@alnoor.example");
        page.Find("#password").Change("correct horse battery staple");
        page.Find("form").Submit();

        SetupForm sent = Assert.Single(Server.Sent<ISetupService, SetupForm>(service => service.SetUpAsync(default!, default)));
        Assert.Equal("استوديو النور", sent.OrganisationName);
        Assert.Equal(BROWSER_TIME_ZONE, sent.TimeZone);
        Assert.Equal([DayOfWeek.Sunday, DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Saturday], sent.WorkWeek.Order());
        Assert.Same(Language.ARABIC, sent.DefaultLanguage);
        Assert.Same(Language.ARABIC, sent.AdminLanguage);
        Assert.Equal("هدى الحربي", sent.AdminName);
        Assert.Equal("huda@alnoor.example", sent.AdminEmail);
        Assert.Equal(Home.ROUTE, Assert.Single(Services.GetRequiredService<BunitNavigationManager>().History).Uri);
    }

    [Theory]
    [InlineData("en", "Use at least 14 characters.")]
    [InlineData("ar", "استخدم 14 حرفًا على الأقل.")]
    public void A_short_password_is_refused_before_anything_is_sent(string code, string refusal)
    {
        UseLanguage(code);
        IRenderedComponent<SetupPage> page = Fill(Render<SetupPage>());

        page.Find("#password").Change("13 characters");
        page.Find("form").Submit();

        Assert.Empty(Server.CallsTo<ISetupService>(service => service.SetUpAsync(default!, default)));
        Assert.Equal(refusal, page.Find("#password-refusal").TextContent);
        Assert.Equal("true", page.Find("#password").GetAttribute("aria-invalid"));
    }

    [Fact]
    public void A_refusal_from_the_server_shows_beside_its_answer()
    {
        UseLanguage("en");
        Server.Refuse<ISetupService>(service => service.SetUpAsync(default!, default), Refusal.UnknownTimeZone);
        IRenderedComponent<SetupPage> page = Fill(Render<SetupPage>());

        page.Find("form").Submit();

        Assert.Equal("Pick a time zone from the list.", page.Find("#time-zone-refusal").TextContent);
    }

    [Fact]
    public void Once_set_up_the_Setup_page_goes_to_sign_in()
    {
        UseLanguage("en");
        Server.Answer<ISignInService, SignInState>(service => service.GetStateAsync(default), new SignInState(true, null, false));

        IRenderedComponent<SetupPage> page = Render<SetupPage>();

        Assert.EndsWith("/sign-in", Services.GetRequiredService<NavigationManager>().Uri);
        Assert.Empty(page.FindAll("form"));
    }

    [Fact]
    public void Setup_shows_no_form_until_it_knows_the_install_is_fresh()
    {
        UseLanguage("en");
        TaskCompletionSource<SignInState> state = Server.Hold<ISignInService, SignInState>(service => service.GetStateAsync(default));

        IRenderedComponent<SetupPage> page = Render<SetupPage>();
        Assert.Empty(page.FindAll("form"));

        state.SetResult(new SignInState(false, null, false));
        page.WaitForElement("form");
    }

    [Fact]
    public void A_setup_someone_else_finished_first_goes_to_sign_in()
    {
        UseLanguage("en");
        Server.Refuse<ISetupService>(service => service.SetUpAsync(default!, default), Refusal.AlreadySetUp);
        IRenderedComponent<SetupPage> page = Fill(Render<SetupPage>());

        page.Find("form").Submit();

        Assert.EndsWith("/sign-in", Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public void Connecting_a_provider_asks_its_settings_and_can_switch_the_admin_off_passwords()
    {
        UseLanguage("en");
        IRenderedComponent<SetupPage> page = Fill(Render<SetupPage>());
        Assert.Empty(page.FindAll("#provider-issuer"));

        ConnectProvider(page);
        page.Find("#admin-uses-provider").Change(true);
        Assert.Empty(page.FindAll("#password"));
        page.Find("form").Submit();

        SetupForm sent = Assert.Single(Server.Sent<ISetupService, SetupForm>(service => service.SetUpAsync(default!, default)));
        Assert.True(sent.ShouldConnectProvider);
        Assert.True(sent.ShouldAdminUseProvider);
        Assert.Equal(
            ("https://login.alnoor.example", "hasana", "s3cret", "alnoor.example"),
            (sent.ProviderIssuer, sent.ProviderClientId, sent.ProviderClientSecret, sent.ProviderAllowedDomains));
        Assert.EndsWith("/sign-in/provider/callback", page.Find("#provider-callback-address").TextContent);
    }

    [Fact]
    public void An_admin_on_the_provider_goes_on_to_sign_in_with_it()
    {
        UseLanguage("en");
        IRenderedComponent<SetupPage> page = Fill(Render<SetupPage>());
        ConnectProvider(page);
        page.Find("#admin-uses-provider").Change(true);

        page.Find("form").Submit();
        Render<SignInPage>();

        AssertAtProvider();
    }

    [Fact]
    public void An_admin_with_a_password_beside_a_provider_goes_home()
    {
        UseLanguage("en");
        IRenderedComponent<SetupPage> page = Fill(Render<SetupPage>());
        ConnectProvider(page);

        page.Find("form").Submit();

        Assert.Equal(Home.ROUTE, Assert.Single(Navigation.History).Uri);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void An_admin_on_a_provider_without_refresh_tokens_reads_the_leaver_notice_before_signing_in_with_it(string code)
    {
        UseLanguage(code);
        Server.Answer<ISetupService, SetupOutcome>(service => service.SetUpAsync(default!, default), new SetupOutcome(true));
        IRenderedComponent<SetupPage> page = Fill(Render<SetupPage>());
        ConnectProvider(page);
        page.Find("#admin-uses-provider").Change(true);

        page.Find("form").Submit();

        Assert.NotEmpty(page.FindAll("#leaver-notice"));
        Assert.Empty(Navigation.History);
        page.Find("#continue").Click();
        Render<SignInPage>();
        AssertAtProvider();
    }

    [Fact]
    public void An_unfinished_provider_is_refused_before_anything_is_sent()
    {
        UseLanguage("en");
        IRenderedComponent<SetupPage> page = Fill(Render<SetupPage>());

        page.Find("#connect-provider").Change(true);
        page.Find("form").Submit();

        Assert.Empty(Server.CallsTo<ISetupService>(service => service.SetUpAsync(default!, default)));
        Assert.Equal("Enter the provider's https address, such as https://login.example.com.", page.Find("#provider-issuer-refusal").TextContent);
    }

    [Theory]
    [InlineData("en", "deactivate them in Hasana")]
    [InlineData("ar", "عطّل حسابه في Hasana")]
    public void A_provider_without_refresh_tokens_shows_the_leaver_notice_before_going_home(string code, string notice)
    {
        UseLanguage(code);
        Server.Answer<ISetupService, SetupOutcome>(service => service.SetUpAsync(default!, default), new SetupOutcome(true));
        IRenderedComponent<SetupPage> page = Fill(Render<SetupPage>());

        page.Find("form").Submit();

        Assert.Contains(notice, page.Find("#leaver-notice").TextContent);
        Assert.Empty(Services.GetRequiredService<BunitNavigationManager>().History);
        page.Find("#continue").Click();
        Assert.Equal(Home.ROUTE, Assert.Single(Services.GetRequiredService<BunitNavigationManager>().History).Uri);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Setup_with_a_provider_fits_a_phone(string code)
    {
        UseLanguage(code);
        IRenderedComponent<SetupPage> page = Render<SetupPage>();

        page.Find("#connect-provider").Change(true);

        AssertFitsAPhone(page);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Setup_fits_a_phone(string code)
    {
        UseLanguage(code);

        AssertFitsAPhone(Render<SetupPage>());
    }

    /// <summary>Checks that the sign-in page after setup sent the browser to the provider, leaving the plain sign-in page to come back to.</summary>
    private void AssertAtProvider()
    {
        Assert.Equal([DefaultServerAnswers.PROVIDER_ADDRESS, SignInPage.ROUTE], Navigation.History.Select(entry => entry.Uri));
        Assert.Null(Navigation.History.Last().Options.HistoryEntryState);
    }

    private static void ConnectProvider(IRenderedComponent<SetupPage> page)
    {
        page.Find("#connect-provider").Change(true);
        page.Find("#provider-issuer").Change("https://login.alnoor.example");
        page.Find("#provider-client-id").Change("hasana");
        page.Find("#provider-client-secret").Change("s3cret");
        page.Find("#provider-allowed-domains").Change("alnoor.example");
    }

    private static IRenderedComponent<SetupPage> Fill(IRenderedComponent<SetupPage> page)
    {
        page.Find("#organisation-name").Change("Al-Noor Studio");
        page.Find("#admin-name").Change("Huda Al-Harbi");
        page.Find("#admin-email").Change("huda@alnoor.example");
        page.Find("#password").Change("correct horse battery staple");
        return page;
    }
}
