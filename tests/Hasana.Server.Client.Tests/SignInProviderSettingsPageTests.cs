using Bunit;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Server.Client.Pages;

namespace Hasana.Server.Client.Tests;

public sealed class SignInProviderSettingsPageTests : LocalisedContextBase
{
    private static readonly ConnectedProvider PROVIDER = new("https://login.alnoor.example", "hasana", ["alnoor.example", "alnoor.sa"], true);

    [Theory]
    [InlineData("en", "Sign-in provider", "Issuer address", "No sign-in provider is connected.")]
    [InlineData("ar", "مزوّد تسجيل الدخول", "عنوان المُصدِر", "لا يوجد مزوّد تسجيل دخول متصل.")]
    public void The_page_speaks_its_language(string code, string title, string issuer, string status)
    {
        UseLanguage(code);

        IRenderedComponent<SignInProviderPage> page = Render<SignInProviderPage>();

        Assert.Equal(title, page.Find("h1").TextContent);
        Assert.Equal(issuer, page.Find("label[for=issuer]").TextContent);
        Assert.Equal(status, page.Find("#provider-status").TextContent.Trim());
        Assert.EndsWith("/sign-in/provider/callback", page.Find("#provider-callback-address").TextContent);
    }

    [Theory]
    [InlineData("en", "If you remove a domain, people who signed in through the provider with an email on it are signed out within 30 minutes and their agents stop; their work stays.")]
    [InlineData("ar", "إذا أزلت نطاقًا، يُسجَّل خروج من دخلوا عبر المزوّد ببريد عليه خلال 30 دقيقة ويتوقف وكلاؤهم، ويبقى عملهم.")]
    public void The_allowed_domains_say_what_removing_one_does(string code, string sentence)
    {
        UseLanguage(code);

        IRenderedComponent<SignInProviderPage> page = Render<SignInProviderPage>();

        string hint = page.Find("#allowed-domains").GetAttribute("aria-describedby")!.Split(' ')[0];
        Assert.EndsWith(sentence, page.Find($"#{hint}").TextContent);
    }

    [Fact]
    public void Saving_sends_the_connection()
    {
        UseLanguage("en");
        IRenderedComponent<SignInProviderPage> page = Render<SignInProviderPage>();

        page.Find("#issuer").Change("https://login.alnoor.example");
        page.Find("#client-id").Change("hasana");
        page.Find("#client-secret").Change("s3cret");
        page.Find("#allowed-domains").Change("alnoor.example");
        page.Find("form").Submit();

        SignInProviderForm sent = Assert.Single(Server.Sent<ISignInProviderService, SignInProviderForm>(service => service.ConnectAsync(default!, default)));
        Assert.Equal(("https://login.alnoor.example", "hasana", "s3cret", "alnoor.example"), (sent.Issuer, sent.ClientId, sent.ClientSecret, sent.AllowedDomains));
    }

    [Fact]
    public void A_connected_provider_fills_the_form_but_never_the_secret()
    {
        UseLanguage("en");
        Server.Answer<ISignInProviderService, SignInProviderSettings>(service => service.GetSettingsAsync(default),
            new SignInProviderSettings(PROVIDER, true, false));

        IRenderedComponent<SignInProviderPage> page = Render<SignInProviderPage>();

        Assert.Equal("https://login.alnoor.example", page.Find("#issuer").GetAttribute("value"));
        Assert.Equal("alnoor.example, alnoor.sa", page.Find("#allowed-domains").GetAttribute("value"));
        Assert.True(string.IsNullOrEmpty(page.Find("#client-secret").GetAttribute("value")));
        Assert.Empty(page.FindAll("#leaver-notice"));
    }

    [Theory]
    [InlineData("en", "does not give Hasana a refresh token at every sign-in", "deactivate them in Hasana")]
    [InlineData("ar", "لا يمنح المزوّد Hasana رمز تحديث في كل تسجيل دخول", "عطّل حسابه في Hasana")]
    public void A_provider_without_refresh_tokens_shows_that_deactivation_is_the_fast_path_for_leavers(string code, string reason, string advice)
    {
        UseLanguage(code);
        Server.Answer<ISignInProviderService, SignInProviderSettings>(service => service.GetSettingsAsync(default),
            new SignInProviderSettings(PROVIDER with { HasRefreshTokens = false }, true, false));

        IRenderedComponent<SignInProviderPage> page = Render<SignInProviderPage>();

        string notice = page.Find("#leaver-notice").TextContent;
        Assert.Contains(reason, notice);
        Assert.Contains(advice, notice);
    }

    [Fact]
    public void Password_sign_in_turns_off_only_once_the_admin_has_signed_in_through_the_provider()
    {
        UseLanguage("en");
        Server.Answer<ISignInProviderService, SignInProviderSettings>(service => service.GetSettingsAsync(default),
            new SignInProviderSettings(PROVIDER, true, false));
        IRenderedComponent<SignInProviderPage> untried = Render<SignInProviderPage>();
        Assert.True(untried.Find("#turn-password-sign-in-off").HasAttribute("disabled"));

        Server.Answer<ISignInProviderService, SignInProviderSettings>(service => service.GetSettingsAsync(default),
            new SignInProviderSettings(PROVIDER, true, true));
        IRenderedComponent<SignInProviderPage> tried = Render<SignInProviderPage>();
        Server.Answer<ISignInProviderService, SignInProviderSettings>(service => service.SwitchPasswordSignInAsync(default!, default),
            new SignInProviderSettings(PROVIDER, false, true));
        tried.Find("#turn-password-sign-in-off").Click();

        Assert.False(Assert.Single(Server.Sent<ISignInProviderService, PasswordSignInSwitch>(service => service.SwitchPasswordSignInAsync(default!, default))).IsOn);
        Assert.Equal("Password sign-in is off: everyone signs in through the provider.", tried.Find("#password-sign-in-status").TextContent);
        Assert.NotEmpty(tried.FindAll("#turn-password-sign-in-on"));
    }

    [Theory]
    [InlineData("en", "Teams come from the provider's groups, so only workspace admins can sign in with a password, and only while the provider fails.")]
    [InlineData("ar", "الفرق تأتي من مجموعات المزوّد، لذا لا يسجّل الدخول بكلمة مرور إلا مسؤولو مساحة العمل، وفقط حين يتعطّل المزوّد.")]
    public void While_teams_come_from_the_providers_groups_the_page_says_whose_password_still_works(string code, string status)
    {
        UseLanguage(code);
        Server.Answer<ISignInProviderService, SignInProviderSettings>(service => service.GetSettingsAsync(default),
            new SignInProviderSettings(PROVIDER, true, true, IsPasswordForAdminsOnly: true));

        Assert.Equal(status, Render<SignInProviderPage>().Find("#password-sign-in-status").TextContent);
    }

    [Fact]
    public void Anyone_but_a_workspace_admin_is_told_only_admins_may_look()
    {
        UseLanguage("en");
        Server.Refuse<ISignInProviderService>(service => service.GetSettingsAsync(default), Refusal.WorkspaceAdminsOnly);

        IRenderedComponent<SignInProviderPage> page = Render<SignInProviderPage>();

        Assert.Equal("Only workspace admins can do this.", page.Find("[role=alert]").TextContent);
        Assert.Empty(page.FindAll("form"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void The_page_fits_a_phone(string code)
    {
        UseLanguage(code);
        Server.Answer<ISignInProviderService, SignInProviderSettings>(service => service.GetSettingsAsync(default),
            new SignInProviderSettings(PROVIDER with { HasRefreshTokens = false }, true, false));

        AssertFitsAPhone(Render<SignInProviderPage>());
    }
}
