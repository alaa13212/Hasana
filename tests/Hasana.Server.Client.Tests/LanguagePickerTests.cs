using Bunit;
using Bunit.TestDoubles;
using Hasana.Domain.Localisation;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace Hasana.Server.Client.Tests;

public sealed class LanguagePickerTests : LocalisedContextBase
{
    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Lists_each_language_in_its_own_name(string code)
    {
        Language language = UseLanguage(code);

        IRenderedComponent<LanguagePicker> picker = Render<LanguagePicker>();

        Assert.Equal(Language.LISTED.Select(listed => listed.NativeName), picker.FindAll("option").Select(option => option.TextContent));
        Assert.Equal(language.NativeName, picker.Find("option[value='" + picker.Find("select").GetAttribute("value") + "']").TextContent);
    }

    [Fact]
    public void Picking_a_language_remembers_it_and_reloads()
    {
        UseLanguage("en");
        IRenderedComponent<LanguagePicker> picker = Render<LanguagePicker>();

        picker.Find("select").Change(IndexOf(Language.ARABIC));

        Assert.Equal(Language.ARABIC.Code, JSInterop.VerifyInvoke("localStorage.setItem").Arguments[1]);
        Assert.True(Services.GetRequiredService<BunitNavigationManager>().History.Single().Options.ForceLoad);
        Assert.Empty(picker.FindAll(".toast"));
    }

    [Theory]
    [InlineData("en", "Your browser blocks saving the language, so it stays as it is.")]
    [InlineData("ar", "يمنع متصفحك حفظ اللغة، لذا تبقى كما هي.")]
    public void A_browser_that_blocks_storage_keeps_the_language_and_says_so(string code, string notice)
    {
        UseLanguage(code);
        JSInterop.SetupVoid("localStorage.setItem", _ => true).SetException(new JSException("Storage is blocked."));
        IRenderedComponent<LanguagePicker> picker = Render<LanguagePicker>();

        picker.Find("select").Change(IndexOf(Language.ENGLISH));

        Assert.Empty(Services.GetRequiredService<BunitNavigationManager>().History);
        Assert.Equal(notice, picker.Find(".toast [role=alert]").TextContent);
    }

    private static string IndexOf(Language language) => Language.LISTED.ToList().IndexOf(language).ToString();
}
