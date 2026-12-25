using Bunit;
using Hasana.Application.Refusals;
using Hasana.Application.Settings;
using Hasana.Application.Turnstile;
using Hasana.Domain.Organisations;
using Hasana.Domain.Turnstile;
using Hasana.Server.Client.Pages;

namespace Hasana.Server.Client.Tests;

/// <summary>The keys to Cloudflare Turnstile on the Organisation settings page.</summary>
public sealed class TurnstileSectionTests : LocalisedContextBase
{
    private const string SITE_KEY = "0x4AAA";

    [Theory]
    [InlineData("en", "Site key", "Secret key", "Save keys", "Cloudflare accepts the keys.", "Replace keys", "Keys entered")]
    [InlineData("ar", "مفتاح الموقع", "المفتاح السري", "حفظ المفتاحين", "يقبل Cloudflare المفتاحين.", "استبدال المفتاحين", "تم إدخال المفتاحين")]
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

        page.Find("#turnstile-site-key").Change(SITE_KEY);
        page.Find("#turnstile-secret").Change("hush");
        page.Find("#turnstile-form").Submit();

        Assert.Equal((SITE_KEY, accepted, replace), (page.Find("#turnstile-current-key").TextContent, page.Find("#turnstile-state").TextContent, page.Find("#turnstile-form button[type=submit]").TextContent.Trim()));
        Assert.True(string.IsNullOrEmpty(page.Find("#turnstile-secret").GetAttribute("value")));
        Assert.Contains(entered, page.Find("#change-list").TextContent);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", TurnstileKeyState.Unchecked, "Saved without a check, because Cloudflare could not be reached.")]
    [InlineData("ar", TurnstileKeyState.Unchecked, "حُفظ المفتاحان دون تحقق لأن الوصول إلى Cloudflare تعذّر.")]
    [InlineData("en", TurnstileKeyState.Refused, "Cloudflare refuses the keys, so nobody without an account can send a form.")]
    [InlineData("ar", TurnstileKeyState.Refused, "يرفض Cloudflare المفتاحين، لذا لا يستطيع أحد بلا حساب إرسال نموذج.")]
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

        page.Find("#turnstile-site-key").Change(SITE_KEY);
        page.Find("#turnstile-secret").Change("wrong");
        page.Find("#turnstile-form").Submit();

        Assert.Contains(told, page.Find("#turnstile-form").TextContent);
        Assert.Equal(SITE_KEY, page.Find("#turnstile-site-key").GetAttribute("value"));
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

    private void AnswerSettings(TurnstileSettings settings) => Server.Answer<ITurnstileService, TurnstileSettings>(service => service.GetSettingsAsync(default), settings);

    private IRenderedComponent<OrganisationSettingsPage> Show() => Render<OrganisationSettingsPage>(parameters => parameters.AddCascadingValue(DefaultServerAnswers.ADMIN));
}
