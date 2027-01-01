using Bunit;
using Hasana.Application.Filtering;
using Hasana.Application.People;
using Hasana.Application.Setup;
using Hasana.Domain.Calendar;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>How the two editors of a condition offer nobody, none and spans of days, and how a condition with them reads.</summary>
public sealed class NoneAndSpanFilterScreenTests : LocalisedContextBase
{
    private static readonly FilterChoices CHOICES = new([new PersonSummary(7, "Sara Nasser", "sara@alnoor.example")], [], [], [], [], [new FilterCustomField("Size", CustomFieldKind.Dropdown, ["None", "Hawk"])], [], null);

    private readonly WorkingCalendar _calendar = new(new CalendarSettings(SetupForm.DEFAULT_WORK_WEEK, "Asia/Riyadh"), new FakeTimeProvider(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero)));

    [Theory]
    [InlineData("en", "Me", "Nobody", "Sara Nasser", "Assignee: Sara Nasser, Nobody")]
    [InlineData("ar", "أنا", "لا أحد", "Sara Nasser", "المكلَّف: Sara Nasser، لا أحد")]
    public void The_filter_menu_lists_nobody_beside_people(string code, string me, string nobody, string sara, string words)
    {
        UseLanguage(code);
        FilterCondition condition = new() { Field = FilterField.Assignee, Operator = FilterOperator.Is };
        IRenderedComponent<FilterConditionStep> step = Step(condition);

        Assert.Equal([me, nobody, sara], step.FindAll("#one-values-options [role=checkbox]").Select(option => option.TextContent.Trim()));
        step.Find("#one-values--none").Click();
        step.Find("#one-values-7").Click();

        Assert.Equal((true, "7"), (condition.HasNone, Assert.Single(condition.Values)));
        Assert.Equal(2, step.FindAll("#one-values-options [aria-checked=true]").Count);
        Assert.EndsWith(words[words.IndexOf(':')..], Words(condition), StringComparison.Ordinal);
        step.Find("#one-values--none").Click();
        Assert.False(condition.HasNone);
        AssertFitsAPhone(step);
    }

    [Theory]
    [InlineData("en", "No value")]
    [InlineData("ar", "بلا قيمة")]
    public void No_answer_stands_apart_from_an_option_called_none_in_both_editors(string code, string none)
    {
        UseLanguage(code);
        FilterCondition condition = new() { Field = FilterField.CustomField, CustomName = "Size", CustomKind = CustomFieldKind.Dropdown, Operator = FilterOperator.Is };
        IRenderedComponent<FilterConditionStep> step = Step(condition);
        IRenderedComponent<FilterConditionRow> row = Row(condition);
        row.Find("#two-values-button").Click();

        Assert.Equal([none, "None", "Hawk"], step.FindAll("#one-values-options [role=checkbox]").Select(option => option.TextContent.Trim()));
        Assert.Equal([none, "None", "Hawk"], row.FindAll("#two-values-options [role=option]").Select(option => option.TextContent.Trim()));
        row.Find("#two-values-None").Click();
        Assert.Equal((false, "None"), (condition.HasNone, Assert.Single(condition.Values)));
        row.Find("#two-values--none").Click();
        Assert.Equal((true, "None"), (condition.HasNone, Assert.Single(condition.Values)));
        row.Find("#two-values-None").Click();
        Assert.Equal((true, 0), (condition.HasNone, condition.Values.Count));
        Assert.Contains(none, row.Find("#two-values-button").TextContent, StringComparison.Ordinal);
        AssertFitsAPhone(row);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Being_related_to_no_task_is_a_button_that_stays_pressed(string code)
    {
        UseLanguage(code);
        FilterCondition condition = new() { Field = FilterField.RelatedTo, Operator = FilterOperator.Is };
        IRenderedComponent<FilterConditionRow> row = Row(condition);

        row.Find("#two-tasks-none").Click();

        Assert.True(condition.HasNone);
        Assert.Equal("true", row.Find("#two-tasks-none").GetAttribute("aria-pressed"));
        row.Find("#two-tasks-none").Click();
        Assert.True(condition.IsUnanswered);
    }

    [Theory]
    [InlineData("en", "Next 30 days", "Last 30 days")]
    [InlineData("ar", "الـ30 يومًا القادمة", "الـ30 يومًا الماضية")]
    public void The_next_and_last_so_many_days_take_the_number_written_beside_them(string code, string next, string last)
    {
        UseLanguage(code);
        FilterCondition condition = Due(new FilterDate());
        IRenderedComponent<FilterConditionStep> step = Step(condition);

        step.Find($"#one-values-{RelativeDay.NextDays}-count").Change("30");
        Assert.EndsWith(next, Words(condition), StringComparison.Ordinal);
        step.Find($"#one-values-{RelativeDay.LastDays}-count").Change("30");
        Assert.Equal((RelativeDay.LastDays, 30), (condition.Date!.Kind, condition.Date.Count));
        Assert.EndsWith(last, Words(condition), StringComparison.Ordinal);
    }

    [Fact]
    public void Picking_the_next_so_many_days_asks_for_the_fourteen_written_there()
    {
        UseLanguage("en");
        FilterCondition condition = Due(new FilterDate());
        IRenderedComponent<FilterConditionStep> step = Step(condition);

        Assert.Equal("14", step.Find($"#one-values-{RelativeDay.NextDays}-count").GetAttribute("value"));
        step.Find($"#one-values-{RelativeDay.NextDays}").Click();

        Assert.Equal((RelativeDay.NextDays, 14), (condition.Date!.Kind, condition.Date.Count));
    }

    [Theory]
    [InlineData("en", "From Tomorrow", "9 – 20 Dec", "The last date is before the first. Change one of them.")]
    [InlineData("ar", "من غدًا", "9 – 20 ديسمبر", "التاريخ الأخير قبل الأول. غيّر أحدهما.")]
    public void A_span_takes_either_end_or_both_and_says_when_it_ends_before_it_starts(string code, string open, string closed, string refusal)
    {
        UseLanguage(code);
        FilterCondition condition = Due(new FilterDate());
        IRenderedComponent<FilterConditionStep> step = Step(condition);

        PickDay(step, ("#one-values-span-from", "2026-12-09"));
        Assert.Equal((RelativeDay.Between, new DateOnly(2026, 12, 9), null), (condition.Date!.Kind, condition.Date.From, condition.Date.To));
        PickDay(step, ("#one-values-span-to", "2026-12-20"));
        Assert.Equal(new DateOnly(2026, 12, 20), condition.Date!.To);
        Assert.EndsWith(closed, Words(condition), StringComparison.Ordinal);

        PickDay(step, ("#one-values-span-to", "2026-12-02"));
        Assert.Equal(refusal, step.Find("#one-values-span-refusal").TextContent);
        Assert.True(condition.IsUnanswered);
        Assert.NotEmpty(step.FindAll("#one-values-span-from-clear, #one-values-span-to-clear"));

        step.Find("#one-values-span-to-clear").Click();
        Assert.Empty(step.FindAll("#one-values-span-refusal"));
        Assert.Equal((new DateOnly(2026, 12, 9), null), (condition.Date!.From, condition.Date.To));
        Assert.Contains(open.Split(' ')[0], Words(condition), StringComparison.Ordinal);
        AssertFitsAPhone(step);
    }

    [Fact]
    public void A_backwards_span_keeps_both_ends_while_the_page_still_shows_the_date_before_it()
    {
        UseLanguage("en");
        FilterDate before = new() { Kind = RelativeDay.Between, From = new DateOnly(2026, 12, 9) };
        FilterDate? given = null;
        IRenderedComponent<FilterSpan> span = Render<FilterSpan>(parameters => parameters
            .Add(one => one.Id, "span").Add(one => one.Date, before).Add(one => one.DateChanged, date => given = date).AddCascadingValue(_calendar));

        PickDay(span, ("#span-to", "2026-12-02"));
        span.Render(parameters => parameters.Add(one => one.Date, given));
        span.Render(parameters => parameters.Add(one => one.Date, before));
        span.Render(parameters => parameters.Add(one => one.Date, given));

        Assert.True(given!.IsUnwritten);
        Assert.Single(span.FindAll("#span-refusal"));
        Assert.Equal(2, span.FindAll("#span-from-clear, #span-to-clear").Count);

        span.Render(parameters => parameters.Add(one => one.Date, before));
        Assert.Empty(span.FindAll("#span-refusal, #span-to-clear"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void The_advanced_filter_offers_the_same_spans(string code)
    {
        UseLanguage(code);
        FilterCondition condition = Due(new FilterDate());
        IRenderedComponent<FilterConditionRow> row = Row(condition);

        row.Find("#two-day").Change(((int)RelativeDay.NextDays).ToString());
        Assert.Equal((RelativeDay.NextDays, 14), (condition.Date!.Kind, condition.Date.Count));
        row.Find("#two-count").Change("30");
        Assert.Equal((RelativeDay.NextDays, 30), (condition.Date!.Kind, condition.Date.Count));
        row.Find("#two-day").Change(((int)RelativeDay.Between).ToString());
        Assert.True(condition.IsUnanswered);
        PickDay(row, ("#two-span-to", "2026-12-20"));

        Assert.Equal((RelativeDay.Between, null, new DateOnly(2026, 12, 20)), (condition.Date!.Kind, condition.Date.From, condition.Date.To));
        Assert.Equal(2, row.FindAll(".filter-span-end label").Select(label => label.TextContent).Distinct().Count());
        AssertFitsAPhone(row);
    }

    private static FilterCondition Due(FilterDate date) => new() { Field = FilterField.DueDate, Operator = FilterOperator.Is, Date = date };

    private static void PickDay<T>(IRenderedComponent<T> screen, (string Id, string Day) picked) where T : Microsoft.AspNetCore.Components.IComponent
    {
        screen.Find(picked.Id).Click();
        screen.Find($"[data-date='{picked.Day}']").Click();
    }

    private IRenderedComponent<FilterConditionStep> Step(FilterCondition condition) => Render<FilterConditionStep>(parameters => parameters
        .Add(step => step.Id, "one").Add(step => step.Condition, condition).Add(step => step.Setup, new FilterEditorSetup(CHOICES, false)).AddCascadingValue(_calendar));

    private IRenderedComponent<FilterConditionRow> Row(FilterCondition condition) => Render<FilterConditionRow>(parameters => parameters
        .Add(row => row.Id, "two").Add(row => row.Condition, condition).Add(row => row.Setup, new FilterEditorSetup(CHOICES, false)).AddCascadingValue(_calendar));

    private string Words(FilterCondition condition)
    {
        IStringLocalizer<Strings> localizer = Services.GetRequiredService<IStringLocalizer<Strings>>();
        return localizer.PlainOf(localizer.WordsOf(condition, new ConditionNaming((_, _) => "Sara Nasser", _calendar))).Replace("\u2068", string.Empty).Replace("\u2069", string.Empty).Trim();
    }
}
