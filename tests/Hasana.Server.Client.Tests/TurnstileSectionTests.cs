using Bunit;
using Hasana.Application.Refusals;
using Hasana.Application.Settings;
using Hasana.Application.Turnstile;
using Hasana.Domain.Organisations;
using Hasana.Domain.Turnstile;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Pages;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>The keys to Cloudflare Turnstile on the Organisation settings page.</summary>
public sealed class TurnstileSectionTests : LocalisedContextBase
{
    private const string SITE_KEY = "0x4AAA";

    private readonly StubBrowserRobotCheck _robotCheck = new();

    public TurnstileSectionTests() => Services.AddSingleton<IBrowserRobotCheck>(_robotCheck);

    [Theory]
    [InlineData("en", "Site key", "Secret key", "Save keys", "Cloudflare accepted the keys.", "Replace keys", "Keys entered")]
    [InlineData("ar", "مفتاح الموقع", "المفتاح السري", "حفظ المفتاحين", "قبل Cloudflare المفتاحين.", "استبدال المفتاحين", "تم إدخال المفتاحين")]
    public void Keys_are_entered_and_the_secret_is_forgotten_and_the_change_list_is_read_again(string code, string siteKey, string secret, string save, string accepted, string replace, string entered)
    {
        UseLanguage(code);
        IRenderedComponent<OrganisationSettingsPage> page = Show();
        Assert.Equal((siteKey, secret, save), (page.Find("label[for=turnstile-site-key]").TextContent, page.Find("label[for=turnstile-secret]").TextContent, page.Find("#turnstile-form button[type=submit]").TextContent.Trim()));
        Assert.Equal("password", page.Find("#turnstile-secret").GetAttribute("type"));
        Assert.Empty(page.FindAll("#turnstile-state, #turnstile-remove"));
        Server.Answer<ITurnstileService, TurnstileSettings>(service => service.SaveKeysAsync(default!, default), new TurnstileSettings(SITE_KEY, TurnstileKeyState.Accepted));
        Server.Answer<IOrganisationSettingsService, IReadOnlyList<SettingChange>>(service => service.GetChangesAsync(default),
            [new SettingChange { Setting = OrganisationSetting.TurnstileKeys, From = [nameof(RecordedKeys.None)], To = [nameof(RecordedKeys.Set)], ChangedBy = "Huda", ChangedAt = DefaultServerAnswers.POSTED }]);

        Enter(page, "hush");

        Assert.StartsWith(accepted, page.Find("#turnstile-state").TextContent);
        Assert.Equal((SITE_KEY, replace), (page.Find("#turnstile-current-key").TextContent, page.Find("#turnstile-form button[type=submit]").TextContent.Trim()));
        Assert.True(string.IsNullOrEmpty(page.Find("#turnstile-secret").GetAttribute("value")));
        Assert.Contains(entered, page.Find("#change-list").TextContent);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", TurnstileKeyState.Unchecked, "Saved without a full check, because Cloudflare could not be reached or did not pass your browser.")]
    [InlineData("ar", TurnstileKeyState.Unchecked, "حُفظ المفتاحان دون تحقق كامل لأن الوصول إلى Cloudflare تعذّر أو لأن متصفحك لم يجتز تحققه.")]
    [InlineData("en", TurnstileKeyState.Refused, "Cloudflare refuses the secret key, so nobody without an account can send a form.")]
    [InlineData("ar", TurnstileKeyState.Refused, "يرفض Cloudflare المفتاح السري، لذا لا يستطيع أحد بلا حساب إرسال نموذج.")]
    public void The_page_says_that_keys_were_saved_unchecked_or_are_refused(string code, TurnstileKeyState state, string told)
    {
        UseLanguage(code);
        AnswerSettings(new TurnstileSettings(SITE_KEY, state));

        Assert.StartsWith(told, Show().Find("#turnstile-state").TextContent);
    }

    [Theory]
    [InlineData("en", "Cloudflare does not accept this secret key.")]
    [InlineData("ar", "لا يقبل Cloudflare هذا المفتاح السري.")]
    public void A_secret_Cloudflare_rejects_is_told_and_what_was_typed_stays(string code, string told)
    {
        UseLanguage(code);
        Server.Refuse<ITurnstileService, TurnstileSettings>(service => service.SaveKeysAsync(default!, default), Refusal.TurnstileKeysRefused);
        IRenderedComponent<OrganisationSettingsPage> page = Show();

        Enter(page, "wrong");

        Assert.Contains(told, page.Find("#turnstile-form").TextContent);
        Assert.Equal(SITE_KEY, page.Find("#turnstile-site-key").GetAttribute("value"));
    }

    [Theory]
    [InlineData("en", "Cloudflare does not accept this site key here.")]
    [InlineData("ar", "لا يقبل Cloudflare مفتاح الموقع هذا هنا.")]
    public void A_site_key_Cloudflare_rejects_in_the_browser_is_told_and_nothing_is_saved(string code, string told)
    {
        UseLanguage(code);
        _robotCheck.Answer = new RobotCheckAnswer(null, IsReached: false, IsSiteKeyAccepted: false);
        IRenderedComponent<OrganisationSettingsPage> page = Show();

        Enter(page, "hush");

        Assert.Contains(told, page.Find("#turnstile-form").TextContent);
        Assert.Equal(new RobotCheckPlace("turnstile-check", SITE_KEY, code), Assert.Single(_robotCheck.Asked));
        Assert.Equal(1, _robotCheck.Ends);
        Assert.Empty(Saved());
        Assert.Equal((SITE_KEY, "hush"), (page.Find("#turnstile-site-key").GetAttribute("value"), page.Find("#turnstile-secret").GetAttribute("value")));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, null, false)]
    [InlineData(false, null, false)]
    public void Keys_are_saved_with_whether_Cloudflare_accepted_the_site_key_in_the_browser(bool isReached, bool? isAccepted, bool isChecked)
    {
        _robotCheck.Answer = new RobotCheckAnswer(null, isReached, isAccepted);
        Server.Answer<ITurnstileService, TurnstileSettings>(service => service.SaveKeysAsync(default!, default), new TurnstileSettings(SITE_KEY, TurnstileKeyState.Unchecked));

        Enter(Show(), "hush");

        TurnstileKeysForm saved = Assert.Single(Saved());
        Assert.Equal((SITE_KEY, "hush", isChecked), (saved.SiteKey, saved.Secret, saved.IsSiteKeyChecked));
    }

    [Theory]
    [InlineData("en", "Hasana cannot read the secret key, so nobody without an account can send a form. Enter the keys again.")]
    [InlineData("ar", "يتعذّر على Hasana قراءة المفتاح السري، لذا لا يستطيع أحد بلا حساب إرسال نموذج. أدخل المفتاحين من جديد.")]
    public void A_secret_that_cannot_be_read_is_told_in_place_of_what_Cloudflare_said(string code, string told)
    {
        UseLanguage(code);
        AnswerSettings(new TurnstileSettings(SITE_KEY, TurnstileKeyState.Accepted, IsSecretReadable: false));

        Assert.Equal(told, Show().Find("#turnstile-state").TextContent);
    }

    [Theory]
    [InlineData("en", "Remove the Turnstile keys?")]
    [InlineData("ar", "هل تريد إزالة مفتاحي Turnstile؟")]
    public void Keys_are_removed_once_confirmed(string code, string asked)
    {
        UseLanguage(code);
        AnswerSettings(new TurnstileSettings(SITE_KEY, TurnstileKeyState.Accepted));
        Server.Answer<ITurnstileService, TurnstileSettings>(service => service.RemoveKeysAsync(default), new TurnstileSettings(null, TurnstileKeyState.Unchecked));
        IRenderedComponent<OrganisationSettingsPage> page = Show();
        Assert.Contains(asked, page.Find("#turnstile-remove-dialog").TextContent);

        page.Find("#turnstile-remove-confirm").Click();

        Assert.Empty(page.FindAll("#turnstile-current-key, #turnstile-state, #turnstile-remove"));
    }

    private static void Enter(IRenderedComponent<OrganisationSettingsPage> page, string secret)
    {
        page.Find("#turnstile-site-key").Change(SITE_KEY);
        page.Find("#turnstile-secret").Change(secret);
        page.Find("#turnstile-form").Submit();
    }

    private IReadOnlyList<TurnstileKeysForm> Saved() => Server.Sent<ITurnstileService, TurnstileKeysForm>(service => service.SaveKeysAsync(default!, default));

    private void AnswerSettings(TurnstileSettings settings) => Server.Answer<ITurnstileService, TurnstileSettings>(service => service.GetSettingsAsync(default), settings);

    private IRenderedComponent<OrganisationSettingsPage> Show() => Render<OrganisationSettingsPage>(parameters => parameters.AddCascadingValue(DefaultServerAnswers.ADMIN));
}
