using System.Globalization;
using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Goals;
using Hasana.Application.Refusals;
using Hasana.Domain.Goals;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Tests.Extensions;

namespace Hasana.Server.Client.Tests;

public sealed class GoalProgressScreenTests : LocalisedContextBase
{
    private static readonly DateTimeOffset BEGAN = new(2026, 9, 1, 9, 0, 0, TimeSpan.Zero);

    /// <summary>A goal of 200 SAR down to 50, now past its target at 20.</summary>
    private static readonly GoalProgress DOWNWARDS = ProgressOf(new GoalMeasure(GoalMeasureKind.Number, "SAR", 200, 50), 125, 20);

    private static readonly GoalProgress HALFWAY = ProgressOf(new GoalMeasure(GoalMeasureKind.Percentage, string.Empty, 0, 100), 50);

    /// <summary>A change of measure, then its sentence in English and in Arabic.</summary>
    public static readonly TheoryData<GoalMeasure, GoalMeasure, string, string> MEASURE_CHANGES = new()
    {
        { GoalMeasure.NONE, HALFWAY.Measure, "changed how the goal is measured from “No measure” to “0% to 100%”", "غيّر قياس الهدف من «بلا قياس» إلى «من 0% إلى 100%»" },
        { HALFWAY.Measure, DOWNWARDS.Measure, "changed how the goal is measured from “0% to 100%” to “200 SAR to 50 SAR”", "غيّر قياس الهدف من «من 0% إلى 100%» إلى «من 200 SAR إلى 50 SAR»" },
        { DOWNWARDS.Measure, DOWNWARDS.Measure with { Target = -1500.5m }, "changed the target from 50 SAR to -1,500.5 SAR", "غيّر القيمة المستهدفة من 50 SAR إلى -1,500.5 SAR" },
        { HALFWAY.Measure, HALFWAY.Measure with { Start = 10 }, "changed the starting value from 0% to 10%", "غيّر قيمة البداية من 0% إلى 10%" },
    };

    [Theory]
    [InlineData("en", "Start: 200 SAR", "Target: 50 SAR", "Progress: 120%")]
    [InlineData("ar", "البداية: 200 SAR", "المستهدف: 50 SAR", "التقدم: 120%")]
    public void Past_the_target_the_bar_is_full_and_the_figure_real(string code, string start, string target, string figure)
    {
        UseLanguage(code);
        IRenderedComponent<GoalPage> page = Show(DOWNWARDS);

        Assert.EndsWith("20 SAR", Words(page.Find("#goal-current")), StringComparison.Ordinal);
        Assert.Equal([start, target], page.FindAll(".goal-standing-ends > span").Select(Words));
        Assert.Equal(("100", "100"), (page.Find("#goal-progress progress").GetAttribute("value"), page.Find("#goal-progress progress").GetAttribute("max")));
        Assert.Equal(figure, Words(page.Find(".progress-figure .sr-only")));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Starting value 200 SAR, 1 Sep", "125 SAR on 6 Sep", "20 SAR on 11 Sep")]
    [InlineData("ar", "قيمة البداية 200 SAR، 1 سبتمبر", "125 SAR في 6 سبتمبر", "20 SAR في 11 سبتمبر")]
    public void The_line_runs_left_to_right_in_every_language_and_reads_as_a_list(string code, string began, string first, string latest)
    {
        UseLanguage(code);
        IRenderedComponent<GoalPage> page = Show(DOWNWARDS);

        Assert.Equal("ltr", page.Find("#goal-line .chart").GetAttribute("dir"));
        Assert.Collection(page.FindAll("#goal-line li > .sr-only").Select(Words), words => Assert.StartsWith(began, words, StringComparison.Ordinal), SetByHuda(first), SetByHuda(latest));
        Assert.Equal(["--share: 100%", "--share: 62.5%", "--share: 10%"], page.FindAll("#goal-line li").Select(point => point.GetAttribute("style")!.Split("; ")[1]));
        double[] along = page.FindAll("#goal-line li").Select(point => double.Parse(point.GetAttribute("style")!.Split("; ")[0][6..^1], CultureInfo.InvariantCulture)).ToArray();
        Assert.Equal((0, true, true), (along[0], along[1] is > 16 and < 17, along[2] is > 33 and < 34));

        static Action<string> SetByHuda(string start) => words =>
        {
            Assert.StartsWith(start, words, StringComparison.Ordinal);
            Assert.EndsWith(DefaultServerAnswers.HUDA.Name, words, StringComparison.Ordinal);
        };
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_value_typed_in_Arabic_digits_is_sent_for_the_line_seen_and_text_that_is_no_number_or_has_a_comma_is_not(string code)
    {
        UseLanguage(code);
        IRenderedComponent<GoalPage> page = Show(HALFWAY);

        page.Find("#set-goal-value-open").Click();
        Assert.Equal(("50", "text", "decimal"), (page.Find("#goal-value").GetAttribute("value"), page.Find("#goal-value").GetAttribute("type"), page.Find("#goal-value").GetAttribute("inputmode")));
        foreach (string typed in new[] { "many", "1,5", "١,٥", "١،٥", "1,500" })
        {
            page.Find("#goal-value").Change(typed);
            page.Find("#set-goal-value-form").Submit();
            Assert.Empty(Values());
            Assert.NotEmpty(page.Find("#goal-value-refusal").TextContent.Trim());
        }

        page.Find("#goal-value").Change("٦٥٫٥");
        page.Find("#set-goal-value-form").Submit();

        page.WaitForAssertion(() => Assert.Equal([(DefaultServerAnswers.GROWTH, HALFWAY.Line, (decimal?)65.5m)], Values().Select(form => (form.GoalId, form.Line, form.Number))));
    }

    [Theory]
    [InlineData("en", "Unit", "Starting value (hours)")]
    [InlineData("ar", "الوحدة", "قيمة البداية (hours)")]
    public void A_goal_without_a_measure_is_given_a_number_with_a_unit(string code, string unit, string start)
    {
        UseLanguage(code);
        IRenderedComponent<GoalPage> page = Show(DefaultServerAnswers.NO_PROGRESS);
        Assert.Empty(page.FindAll("#goal-current, #goal-line, #set-goal-value-open"));

        page.Find("#goal-unmeasured .dialog-link").Click();
        Assert.Equal(("0", "100"), (page.Find("#goal-start").GetAttribute("value"), page.Find("#goal-target").GetAttribute("value")));
        page.Find("#goal-measure-kind-Number").Change(true);
        Assert.Equal(unit, page.Find("label[for=goal-unit]").TextContent);
        page.Find("#change-goal-measure-form").Submit();
        Assert.Empty(Measures());
        page.Find("#goal-unit").Change("hours");
        page.Find("#goal-target").Change("-٤٠");
        Assert.Equal(start, Words(page.Find("label[for=goal-start]")));
        AssertFitsAPhone(page);
        page.Find("#change-goal-measure-form").Submit();

        page.WaitForAssertion(() => Assert.Equal([(GoalMeasureKind.Number, "hours", (decimal?)0m, (decimal?)-40m)], Measures().Select(form => (form.Kind, form.Unit, form.Start, form.Target))));
    }

    [Theory]
    [InlineData("en", "The goal goes back to its starting value and a new line begins.", "The current value, the progress bar and the line go.")]
    [InlineData("ar", "يعود الهدف إلى قيمة البداية ويبدأ خط جديد.", "تزول القيمة الحالية وشريط التقدم والخط،")]
    public void Changing_the_way_or_unit_warns_what_becomes_of_the_line_and_a_target_at_the_start_is_not_sent(string code, string renewed, string ended)
    {
        UseLanguage(code);
        IRenderedComponent<GoalPage> page = Show(DOWNWARDS);
        page.Find("#change-goal-measure-open").Click();
        page.Find("#goal-target").Change("200");
        Assert.Empty(page.FindAll("#goal-line-ending"));
        page.Find("#change-goal-measure-form").Submit();
        Assert.Empty(Measures());

        page.Find("#goal-unit").Change("USD");
        Assert.StartsWith(renewed, Words(page.Find("#goal-line-ending")), StringComparison.Ordinal);
        page.Find("#goal-measure-kind-None").Change(true);
        Assert.Empty(page.FindAll("#goal-unit, #goal-start, #goal-target"));
        Assert.StartsWith(ended, Words(page.Find("#goal-line-ending")), StringComparison.Ordinal);
        AssertFitsAPhone(page);
        page.Find("#change-goal-measure-form").Submit();
        page.WaitForAssertion(() => Assert.Equal([GoalMeasureKind.None], Measures().Select(form => form.Kind)));
    }

    [Theory]
    [InlineData("en", "Someone changed how this goal is measured meanwhile, so nothing was saved.")]
    [InlineData("ar", "غيّر أحدهم طريقة قياس هذا الهدف في هذه الأثناء، فلم يُحفظ شيء.")]
    public void A_measure_someone_else_changed_meanwhile_is_shown_in_place_of_the_one_seen(string code, string refusal)
    {
        UseLanguage(code);
        Server.Refuse<IGoalProgressService>(service => service.SetMeasureAsync(default!, default), Refusal.GoalMeasureChanged);
        IRenderedComponent<GoalPage> page = Show(HALFWAY);
        page.Find("#change-goal-measure-open").Click();
        page.Find("#goal-start").Change("10");
        GoalMeasure changed = HALFWAY.Measure with { Target = 200 };
        Server.Answer<IGoalProgressService, GoalProgress>(service => service.GetProgressAsync(0, default), HALFWAY with { Measure = changed });
        page.Find("#change-goal-measure-form").Submit();

        page.WaitForAssertion(() => Assert.Equal(("0", "200"), (page.Find("#goal-start").GetAttribute("value"), page.Find("#goal-target").GetAttribute("value"))));
        Assert.Contains(refusal, page.Find("#change-goal-measure-form").TextContent);
        AssertFitsAPhone(page);
        page.Find("#change-goal-measure-form").Submit();
        page.WaitForAssertion(() => Assert.Equal([HALFWAY.Measure, changed], Measures().Select(form => form.Seen)));
    }

    [Fact]
    public void A_value_set_for_a_measure_changed_meanwhile_shows_the_current_value()
    {
        Server.Refuse<IGoalProgressService>(service => service.SetValueAsync(default!, default), Refusal.GoalMeasureChanged);
        IRenderedComponent<GoalPage> page = Show(HALFWAY);
        page.Find("#set-goal-value-open").Click();
        page.Find("#goal-value").Change("60");
        Server.Answer<IGoalProgressService, GoalProgress>(service => service.GetProgressAsync(0, default), DOWNWARDS with { Line = HALFWAY.Line + 1 });
        page.Find("#set-goal-value-form").Submit();

        page.WaitForAssertion(() => Assert.Equal(("20", "Current value (SAR)"), (page.Find("#goal-value").GetAttribute("value"), Words(page.Find("label[for=goal-value]")))));
        page.Find("#set-goal-value-form").Submit();
        page.WaitForAssertion(() => Assert.Equal([HALFWAY.Line, HALFWAY.Line + 1], Values().Select(form => form.Line)));
    }

    [Theory]
    [InlineData("en", "Earlier values (1)", "All values (2)")]
    [InlineData("ar", "القيم السابقة (1)", "كل القيم (2)")]
    public void Every_value_can_be_removed_the_earlier_ones_with_their_old_unit_too(string code, string earlier, string all)
    {
        UseLanguage(code);
        GoalValueRow old = new(77, new GoalAmount(GoalMeasureKind.Number, "ساعة", 12), DefaultServerAnswers.HUDA, BEGAN);
        IRenderedComponent<GoalPage> page = Show(DOWNWARDS with { EarlierValues = [old] });

        Assert.Equal((earlier, all), (page.Find("#goal-earlier-values summary").TextContent, page.Find("#goal-values summary").TextContent));
        Assert.Equal(["20 SAR", "125 SAR"], page.FindAll("#goal-values .goal-value-amount").Select(Words));
        Assert.Equal("12 ساعة", Words(page.Find("#goal-value-77 .goal-value-amount")));
        page.Find("#remove-goal-value-77-confirm").Click();
        page.Find("#remove-goal-value-1-confirm").Click();

        page.WaitForAssertion(() => Assert.Equal([77L, 1L], Server.CallsTo<IGoalProgressService>(service => service.RemoveValueAsync(0, 0, default)).Select(call => call.Arguments[1].GetInt64())));
        AssertFitsAPhone(page);
    }

    [Fact]
    public void An_owner_who_may_not_change_the_goal_sets_its_value_and_any_other_reader_only_looks()
    {
        IRenderedComponent<GoalPage> owner = Show(DOWNWARDS, canEdit: false);
        Assert.Single(owner.FindAll("#set-goal-value-open"));
        Assert.Empty(owner.FindAll("#change-goal-measure-open"));

        IRenderedComponent<GoalPage> reader = Show(DOWNWARDS with { CanSetValue = false }, canEdit: false);
        Assert.Single(reader.FindAll("#goal-line"));
        Assert.Empty(reader.FindAll("#set-goal-value-open, #goal-values button"));

        Assert.Empty(Show(DefaultServerAnswers.NO_PROGRESS, canEdit: false).FindAll("#goal-progress"));
    }

    [Fact]
    public void A_measured_goal_without_values_stands_at_its_start_with_no_line()
    {
        IRenderedComponent<GoalPage> page = Show(DOWNWARDS with { Values = [], Current = 200 });

        Assert.Equal("Progress: 0%", Words(page.Find(".progress-figure .sr-only")));
        Assert.Empty(page.FindAll("#goal-line, #goal-values"));
    }

    [Fact]
    public void A_value_removed_by_someone_else_meanwhile_says_so()
    {
        Server.Refuse<IGoalProgressService>(service => service.RemoveValueAsync(0, 0, default), Refusal.UnknownGoalValue);
        IRenderedComponent<GoalPage> page = Show(HALFWAY);

        page.Find("#remove-goal-value-1-confirm").Click();

        page.WaitForAssertion(() => Assert.Contains("This value was already removed.", page.Find("#goal-progress-line").TextContent));
    }

    [Theory]
    [MemberData(nameof(MEASURE_CHANGES))]
    public void The_activity_tells_which_part_of_the_measure_changed(GoalMeasure before, GoalMeasure after, string words, string arabicWords)
    {
        GoalActivityView entry = new(DefaultServerAnswers.HUDA.AsActor(), DefaultServerAnswers.POSTED, GoalActivityKind.MeasureChanged) { FromMeasure = before, ToMeasure = after };

        foreach ((string code, string expected) in new[] { ("en", words), ("ar", arabicWords) })
        {
            UseLanguage(code);
            Server.Answer<IGoalService, GoalDetail>(service => service.GetGoalAsync(0, default), DefaultServerAnswers.GROWTH_DETAIL with { LatestActivity = [entry] });
            IRenderedComponent<GoalPage> page = Render<GoalPage>(parameters => parameters.Add(shown => shown.GoalId, DefaultServerAnswers.GROWTH));
            Assert.Equal($"{DefaultServerAnswers.HUDA.Name} {expected}", Words(page.Find("#goal-activity .activity-text")));
        }
    }

    /// <summary>The progress of a goal whose values, numbered from 1, were set 5 days apart.</summary>
    private static GoalProgress ProgressOf(GoalMeasure measure, params decimal[] numbers) => new()
    {
        Measure = measure,
        Line = 3,
        LineStartedAt = BEGAN,
        Current = numbers[^1],
        Values = numbers.Select((number, index) => new GoalValueRow(index + 1, measure.AmountOf(number), DefaultServerAnswers.HUDA, BEGAN.AddDays(5 * (index + 1)))).ToList(),
        EarlierValues = [],
        CanSetValue = true,
    };

    /// <summary>The text of <paramref name="element" /> as it reads, without the marks that isolate its parts.</summary>
    private static string Words(IElement element) => Flat(element.TextContent.Replace("\u2068", "").Replace("\u2069", "")).Trim();

    private IRenderedComponent<GoalPage> Show(GoalProgress progress, bool canEdit = true)
    {
        Server.Answer<IGoalService, GoalDetail>(service => service.GetGoalAsync(0, default), DefaultServerAnswers.GROWTH_DETAIL with { CanEdit = canEdit });
        Server.Answer<IGoalProgressService, GoalProgress>(service => service.GetProgressAsync(0, default), progress);
        return Render<GoalPage>(parameters => parameters.Add(page => page.GoalId, DefaultServerAnswers.GROWTH));
    }

    private IReadOnlyList<GoalValueForm> Values() => Server.Sent<IGoalProgressService, GoalValueForm>(service => service.SetValueAsync(default!, default));

    private IReadOnlyList<GoalMeasureForm> Measures() => Server.Sent<IGoalProgressService, GoalMeasureForm>(service => service.SetMeasureAsync(default!, default));
}
