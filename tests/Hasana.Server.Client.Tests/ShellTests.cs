using System.Text.RegularExpressions;
using AngleSharp.Dom;
using Bunit;
using Hasana.Server.Client.Layout;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed partial class ShellTests : LocalisedContextBase
{
    private const int PHONE_WIDTH_PX = 320;
    private const int TAILWIND_SPACING_PX = 4;
    private const string SET_ROOT_ATTRIBUTE = "document.documentElement.setAttribute";

    [Theory]
    [InlineData("en", "Settings", "Home", "Language")]
    [InlineData("ar", "الإعدادات", "الرئيسية", "اللغة")]
    public void Shell_speaks_its_language(string code, string settings, string home, string language)
    {
        UseLanguage(code);

        IRenderedComponent<MainLayout> shell = Render<MainLayout>();

        Assert.Equal(settings, shell.Find(".dropdown summary").GetAttribute("aria-label"));
        Assert.Equal(home, shell.Find(".drawer-side a").TextContent);
        Assert.Equal(language, shell.Find("dialog h2").TextContent);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Shell_is_built_from_daisyUI_components(string code)
    {
        UseLanguage(code);

        IRenderedComponent<MainLayout> shell = Render<MainLayout>();

        Assert.NotNull(shell.Find("nav.navbar"));
        Assert.NotNull(shell.Find(".drawer > input.drawer-toggle"));
        Assert.NotNull(shell.Find("details.dropdown > ul.dropdown-content"));
        IElement dialog = shell.Find("dialog.modal");
        Assert.Equal(dialog.Id, shell.Find("[command=show-modal]").GetAttribute("commandfor"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Shell_fits_a_phone_in_either_direction(string code)
    {
        UseLanguage(code);

        IRenderedComponent<MainLayout> shell = Render<MainLayout>();

        IElement drawer = shell.Find(".drawer");
        Assert.DoesNotContain("drawer-open", drawer.ClassList);
        Assert.Contains("lg:drawer-open", drawer.ClassList);
        Assert.Equal("shell-drawer", shell.Find(".navbar label").GetAttribute("for"));
        Assert.Empty(shell.FindAll("[style]"));
        Assert.All(shell.FindAll("[class]").SelectMany(element => element.ClassList), FitsAPhone);
    }

    [Theory]
    [InlineData("en", "ltr")]
    [InlineData("ar", "rtl")]
    public async Task Starting_sets_lang_and_dir_on_html(string picked, string direction)
    {
        UseLanguage("en");
        JSInterop.Setup<string?>("localStorage.getItem", _ => true).SetResult(picked);

        await Services.GetRequiredService<LanguageSelection>().StartAsync();

        IReadOnlyList<JSRuntimeInvocation> calls = JSInterop.VerifyInvoke(SET_ROOT_ATTRIBUTE, calledTimes: 2);
        Assert.Equal(["lang", picked], calls[0].Arguments);
        Assert.Equal(["dir", direction], calls[1].Arguments);
    }

    private static void FitsAPhone(string cssClass)
    {
        Match width = FixedWidth().Match(cssClass);
        if (!width.Success)
            return;

        Assert.True(int.Parse(width.Groups["units"].Value) * TAILWIND_SPACING_PX <= PHONE_WIDTH_PX, $"{cssClass} is wider than a phone.");
    }

    [GeneratedRegex(@"^(?:\w+:)*(?:min-)?w-(?<units>\d+)$")]
    private static partial Regex FixedWidth();
}
