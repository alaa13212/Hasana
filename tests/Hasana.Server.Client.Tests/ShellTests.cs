using AngleSharp.Dom;
using Bunit;
using Hasana.Server.Client.Layout;
using Hasana.Server.Client.Localisation;
using Bunit.TestDoubles;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class ShellTests : LocalisedContext
{
    [Theory]
    [InlineData(Language.ENGLISH, "ltr", "Language")]
    [InlineData(Language.ARABIC, "rtl", "اللغة")]
    public void Shell_follows_the_direction_and_words_of_its_language(string language, string direction, string label)
    {
        UseLanguage(language);

        IRenderedComponent<MainLayout> shell = Render<MainLayout>();

        IElement root = shell.Find(".shell");
        Assert.Equal(direction, root.GetAttribute("dir"));
        Assert.Equal(language, root.GetAttribute("lang"));
        Assert.Contains(label, shell.Find(".language-picker").TextContent);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Shell_carries_no_physical_layout_inline(string language)
    {
        UseLanguage(language);

        IRenderedComponent<MainLayout> shell = Render<MainLayout>();

        Assert.Empty(shell.FindAll("[style]"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Language_picker_lists_each_language_in_its_own_name(string language)
    {
        UseLanguage(language);

        IRenderedComponent<MainLayout> shell = Render<MainLayout>();

        string[] options = shell.FindAll("option").Select(option => option.TextContent).ToArray();
        Assert.Equal(["English", "العربية"], options);
        Assert.Equal(language, shell.Find("select").GetAttribute("value"));
    }

    [Fact]
    public void Picking_a_language_remembers_it_and_reloads()
    {
        UseLanguage(Language.ENGLISH);
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();

        shell.Find("select").Change(Language.ARABIC);

        Assert.Equal([Language.STORAGE_KEY, Language.ARABIC], JSInterop.VerifyInvoke("localStorage.setItem").Arguments);
        Assert.True(Services.GetRequiredService<BunitNavigationManager>().History.First().Options.ForceLoad);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Typed_text_is_shown_as_typed_in_its_own_direction(string language)
    {
        UseLanguage(language);
        const string typed = "مراجعة Q4 budget";

        IRenderedComponent<UserText> text = Render<UserText>(parameters => parameters.Add(component => component.Text, typed));

        IElement isolate = text.Find("bdi");
        Assert.Equal(typed, isolate.TextContent);
    }
}
