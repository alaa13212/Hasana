using Bunit;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Tests;

/// <summary>Mixed Arabic and English text on a screen, in interface words of either language.</summary>
public sealed class MixedDirectionTests : LocalisedContextBase
{
    private const string TYPED = "مراجعة Q4 budget";

    private IStringLocalizer<Strings> Localizer => Services.GetRequiredService<IStringLocalizer<Strings>>();

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Rich_text_keeps_the_directions_the_server_gave_its_parts_and_sets_none_around_them(string code)
    {
        UseLanguage(code);
        const string html = "<p dir=\"rtl\">React هي المكتبة</p><p dir=\"ltr\">أحمد joined the team</p>";

        IRenderedComponent<RichTextView> view = Render<RichTextView>(parameters => parameters.Add(component => component.Html, html));

        Assert.False(view.Find("div").HasAttribute("dir"));
        Assert.Equal(["rtl", "ltr"], view.FindAll("p").Select(paragraph => paragraph.GetAttribute("dir")));
    }

    [Theory]
    [InlineData("en", "Private task")]
    [InlineData("ar", "مهمة خاصة")]
    public void A_private_mention_is_isolated_in_the_direction_of_the_reader_s_words(string code, string words)
    {
        UseLanguage(code);

        IRenderedComponent<RichHtml> text = Render<RichHtml>(parameters => parameters
            .Add(component => component.Html, "<p dir=\"rtl\">راجع <span class=\"mention mention-private\" data-kind=\"task\"></span></p>"));

        Assert.Equal(words, text.Find(".mention-private[dir=auto]").TextContent);
    }

    [Theory]
    [InlineData("en", "\u2068مراجعة Q4 budget\u2069, \u2068Art\u2069")]
    [InlineData("ar", "\u2068مراجعة Q4 budget\u2069، \u2068Art\u2069")]
    public void Names_in_a_line_of_plain_text_are_each_isolated(string code, string expected)
    {
        UseLanguage(code);

        Assert.Equal(expected, Localizer.ListOf([TYPED, "Art"]));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void An_option_starts_with_its_name_as_typed_and_isolates_the_other_text(string code)
    {
        UseLanguage(code);

        string option = Localizer.OptionText("PersonAndEmail", TYPED, "sara@alnoor.example");

        Assert.StartsWith(TYPED, option);
        Assert.Contains("\u2068sara@alnoor.example\u2069", option);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void An_option_whose_name_looks_like_a_placeholder_shows_it_as_typed(string code)
    {
        UseLanguage(code);

        Assert.StartsWith("{0} {1}", Localizer.OptionText("PersonAndEmail", "{0} {1}", "sara@alnoor.example"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Each_option_of_a_list_takes_its_own_direction(string code)
    {
        UseLanguage(code);

        IRenderedComponent<OptionPicker<string>> picker = Render<OptionPicker<string>>(parameters => parameters
            .Add(component => component.Items, [TYPED, "Art"])
            .Add(component => component.Value, TYPED)
            .Add(component => component.Label, "Teams")
            .Add(component => component.ItemText, name => name));

        Assert.All(picker.FindAll("option"), option => Assert.Equal("auto", option.GetAttribute("dir")));
        Assert.Equal([TYPED, "Art"], picker.FindAll("option").Select(option => option.TextContent));
    }
}
