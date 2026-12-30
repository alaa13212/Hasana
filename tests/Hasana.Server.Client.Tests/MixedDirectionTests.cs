using Bunit;
using Hasana.Application.Filtering;
using Hasana.Domain.Localisation;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Forms;
using Hasana.Server.Client.Localisation;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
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
    [InlineData("en", "Awaiting مراجعة Q4 budget, Art")]
    [InlineData("ar", "بانتظار مراجعة Q4 budget، Art")]
    public void Names_in_a_line_on_the_page_are_each_isolated_by_an_element_and_copy_as_typed(string code, string expected)
    {
        UseLanguage(code);

        IRenderedComponent<IComponent> line = Render(Localizer.WithUserText("AsanaAwaitingLeads", new ListedText([TYPED, "Art"])));

        Assert.Equal([TYPED, "Art"], line.FindAll("bdi[dir=auto]").Select(name => name.TextContent));
        Assert.Equal(expected, TextOf(line));
    }

    [Theory]
    [InlineData("en", "مراجعة Q4 budget is not A, B", "Remove \u2068\u2068مراجعة Q4 budget\u2069 is not \u2068A\u2069, \u2068B\u2069\u2069", "Status: To do, Done")]
    [InlineData("ar", "مراجعة Q4 budget ليس A، B", "إزالة \u2068\u2068مراجعة Q4 budget\u2069 ليس \u2068A\u2069، \u2068B\u2069\u2069", "الحالة: للتنفيذ، تم")]
    public void A_filter_chip_isolates_typed_names_by_elements_on_the_page_and_by_marks_in_its_label(string code, string field, string label, string status)
    {
        UseLanguage(code);
        FilterGroup where = new()
        {
            Conditions =
            [
                new FilterCondition { Field = FilterField.CustomField, CustomName = TYPED, CustomKind = CustomFieldKind.Dropdown, Operator = FilterOperator.IsNot, Values = ["A", "B"] },
                new FilterCondition { Field = FilterField.Status, Operator = FilterOperator.Is, Values = [nameof(WorkStatus.ToDo), nameof(WorkStatus.Done)] },
            ],
        };

        IRenderedComponent<FilterChips> chips = Render<FilterChips>(parameters => parameters.Add(component => component.Text, FilterAddress.Write(where)));

        Assert.Equal([field, status], chips.FindAll(".filter-chip-open").Select(chip => chip.TextContent.Trim()));
        Assert.Equal([TYPED, "A", "B"], chips.FindAll(".filter-chip-open bdi").Select(name => name.TextContent));
        Assert.Equal(label, chips.Find("#filter-chip-0-remove").GetAttribute("aria-label"));
    }

    [Theory]
    [InlineData("en", "Every week on Monday, Friday")]
    [InlineData("ar", "كل أسبوع في الاثنين، الجمعة")]
    public void The_weekdays_a_task_repeats_on_are_listed_as_the_language_does(string code, string expected)
    {
        UseLanguage(code);

        Assert.Equal(expected, Localizer.Describe(new RepeatPattern(RepeatKind.Weekly, RepeatUnit.Week, 1, [DayOfWeek.Monday, DayOfWeek.Friday])));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void An_option_starts_with_its_name_as_typed_and_isolates_the_other_text(string code)
    {
        UseLanguage(code);

        string option = Localizer.OptionText(new OptionWords("PersonAndEmail", TYPED), "sara@alnoor.example");

        Assert.StartsWith(TYPED, option, StringComparison.Ordinal);
        Assert.Contains("\u2068sara@alnoor.example\u2069", option, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void An_option_whose_name_looks_like_a_placeholder_shows_it_as_typed(string code)
    {
        UseLanguage(code);

        Assert.StartsWith("{0} {1}", Localizer.OptionText(new OptionWords("PersonAndEmail", "{0} {1}"), "sara@alnoor.example"), StringComparison.Ordinal);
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

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void A_text_box_follows_what_is_typed_and_can_be_told_empty_by_its_placeholder(bool isWrapping, bool isMultiline)
    {
        IRenderedComponent<TextField> field = RenderField(parameters => parameters
            .Add(component => component.IsWrapping, isWrapping)
            .Add(component => component.IsMultiline, isMultiline));

        Assert.Equal("auto", field.Find("#name").GetAttribute("dir"));
        Assert.Equal(" ", field.Find("#name").GetAttribute("placeholder"));
    }

    [Fact]
    public void The_boxes_for_a_listed_name_a_wizard_answer_and_a_link_s_words_can_be_told_empty_by_their_placeholder()
    {
        IReadOnlyList<string> names = [string.Empty];
        IRenderedComponent<NameListField<string>> list = Render<NameListField<string>>(parameters => parameters
            .Add(component => component.Id, "names")
            .Add(component => component.Legend, "Reasons")
            .Add(component => component.Value, names)
            .Add(component => component.ValueExpression, () => names)
            .Add(component => component.NameOf, name => name)
            .Add(component => component.Rename, (_, name) => name)
            .Add(component => component.NewItem, () => string.Empty)
            .Add(component => component.AddText, "Add reason")
            .Add(component => component.RowLabel, number => $"Reason {number}")
            .AddCascadingValue(new EditContext(new object())));
        IRenderedComponent<WizardTextBox> answer = Render<WizardTextBox>(parameters => parameters
            .Add(component => component.Id, "answer")
            .Add(component => component.Label, "Note")
            .Add(component => component.LabelledBy, "question")
            .Add(component => component.Value, string.Empty));
        IRenderedComponent<LinkBox> link = Render<LinkBox>(parameters => parameters
            .Add(component => component.Id, "link")
            .Add(component => component.Link, new LinkText(string.Empty, string.Empty)));

        Assert.All([list.Find("#names-0"), answer.Find("#answer"), link.Find("#link-words")], box =>
        {
            Assert.Equal("auto", box.GetAttribute("dir"));
            Assert.Equal(" ", box.GetAttribute("placeholder"));
        });
    }

    [Fact]
    public void A_text_box_with_a_set_direction_and_a_placeholder_keeps_them()
    {
        IRenderedComponent<TextField> field = RenderField(parameters => parameters
            .Add(component => component.Direction, TextDirection.Ltr)
            .Add(component => component.Placeholder, "sara@alnoor.example"));

        Assert.Equal("ltr", field.Find("#name").GetAttribute("dir"));
        Assert.Equal("sara@alnoor.example", field.Find("#name").GetAttribute("placeholder"));
    }

    private IRenderedComponent<TextField> RenderField(Action<ComponentParameterCollectionBuilder<TextField>> build)
    {
        string? typed = TYPED;
        return Render<TextField>(parameters =>
        {
            parameters
                .Add(component => component.Id, "name")
                .Add(component => component.Label, "Name")
                .Add(component => component.Value, typed)
                .Add(component => component.ValueExpression, () => typed)
                .AddCascadingValue(new EditContext(new object()));
            build(parameters);
        });
    }

    private static string TextOf(IRenderedComponent<IComponent> line) => string.Concat(line.Nodes.Select(node => node.TextContent));
}
