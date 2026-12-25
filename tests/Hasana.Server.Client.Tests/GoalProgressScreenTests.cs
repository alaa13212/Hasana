using System.Globalization;
using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Goals;
using Hasana.Application.Refusals;
using Hasana.Domain.Goals;
using Hasana.Domain.Visibility;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Tests.Extensions;

namespace Hasana.Server.Client.Tests;

public sealed class GoalProgressScreenTests : LocalisedContextBase
{
    private static readonly DateTimeOffset BEGAN = new(2026, 9, 1, 9, 0, 0, TimeSpan.Zero);

    /// <summary>A goal of 200 SAR down to 50, now past its target at 20.</summary>
    private static readonly GoalProgress DOWNWARDS = ProgressOf(new GoalMeasure(GoalMeasureKind.Number, "SAR", 200, 50), 125, 20);

    private static readonly GoalProgress HALFWAY = ProgressOf(new GoalMeasure(GoalMeasureKind.Percentage, string.Empty, 0, 100), 50);

    /// <summary>A goal at 45.67% of its sub-goals' average, kept at 30% and 40% on the days before.</summary>
    private static readonly GoalProgress AVERAGED = ProgressOf(GoalMeasure.AverageOf(GoalMeasureKind.SubgoalAverage), 30, 40) with
    {
        Values = [DailyValue(1, 30), DailyValue(2, 40)],
        Current = 45.67m,
        CurrentAt = BEGAN.AddDays(12),
    };

    /// <summary>A change of measure, then its sentence in English and in Arabic.</summary>
    public static readonly TheoryData<GoalMeasure, GoalMeasure, string, string> MEASURE_CHANGES = new()
    {
        { GoalMeasure.NONE, HALFWAY.Measure, "changed how the goal is measured from “No measure” to “0% to 100%”", "غيّر قياس الهدف من «بلا قياس» إلى «من 0% إلى 100%»" },
        { HALFWAY.Measure, DOWNWARDS.Measure, "changed how the goal is measured from “0% to 100%” to “200 SAR to 50 SAR”", "غيّر قياس الهدف من «من 0% إلى 100%» إلى «من 200 SAR إلى 50 SAR»" },
        { DOWNWARDS.Measure, DOWNWARDS.Measure with { Target = -1500.5m }, "changed the target from 50 SAR to -1,500.5 SAR", "غيّر القيمة المستهدفة من 50 SAR إلى -1,500.5 SAR" },
        { HALFWAY.Measure, HALFWAY.Measure with { Start = 10 }, "changed the starting value from 0% to 10%", "غيّر قيمة البداية من 0% إلى 10%" },
        { HALFWAY.Measure, AVERAGED.Measure, "changed how the goal is measured from “0% to 100%” to “Average of sub-goals”", "غيّر قياس الهدف من «من 0% إلى 100%» إلى «متوسط الأهداف الفرعية»" },
        { GoalMeasure.NONE, DOWNWARDS.Measure with { Kind = GoalMeasureKind.SubgoalSum }, "changed how the goal is measured from “No measure” to “Sum of sub-goals, 200 SAR to 50 SAR”", "غيّر قياس الهدف من «بلا قياس» إلى «مجموع الأهداف الفرعية، من 200 SAR إلى 50 SAR»" },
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
    [InlineData("en", "A new line begins at the starting value.", "The current value, the progress bar and the line go.")]
    [InlineData("ar", "يبدأ خط جديد من قيمة البداية.", "تزول القيمة الحالية وشريط التقدم والخط،")]
    public void Changing_the_way_or_unit_warns_what_becomes_of_the_line_and_a_target_at_the_start_is_not_sent(string code, string renewed, string ended)
    {
        UseLanguage(code);
        IRenderedComponent<GoalPage> page = Show(DOWNWARDS);
        page.Find("#change-goal-measure-open").Click();
        page.Find("#goal-target").Change("200");
        Assert.Empty(page.FindAll("#goal-line-ending"));
        page.Find("#change-goal-measure-form").Submit();
        Assert.Empty(Measures());

        page.Find("#goal-unit").Change("sar");
        Assert.Empty(page.FindAll("#goal-line-ending"));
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

    [Theory]
    [InlineData("en", "Average of sub-goals", "Daily value 30%, 6 Sep", "Latest value 45%, 13 Sep")]
    [InlineData("ar", "متوسط الأهداف الفرعية", "القيمة اليومية 30%، 6 سبتمبر", "أحدث قيمة 45%، 13 سبتمبر")]
    public void An_automatic_goal_shows_its_daily_values_and_the_latest_and_takes_none_by_hand(string code, string way, string daily, string latest)
    {
        UseLanguage(code);
        IRenderedComponent<GoalPage> page = Show(AVERAGED);

        Assert.EndsWith("45%", Words(page.Find("#goal-current")), StringComparison.Ordinal);
        Assert.Equal(way, page.Find("#goal-source").TextContent);
        IReadOnlyList<string> points = page.FindAll("#goal-line li > .sr-only").Select(Words).ToList();
        Assert.Equal(3, points.Count);
        Assert.Equal([true, true, false], page.FindAll("#goal-line li").Select(point => point.ClassList.Contains("is-daily")));
        Assert.StartsWith(daily, points[0], StringComparison.Ordinal);
        Assert.StartsWith(latest, points[2], StringComparison.Ordinal);
        IReadOnlyList<string> styles = page.FindAll("#goal-line li.is-sliced").Select(point => point.GetAttribute("style")!).ToList();
        Assert.Equal(styles.SkipLast(1).Select(style => PartOf(style, "--to")), styles.Skip(1).Select(style => PartOf(style, "--from")));
        Assert.Empty(page.FindAll("#set-goal-value-open, .goal-standing-ends, #goal-values button"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "From Asana", "From Asana 40, 6 Sep")]
    [InlineData("ar", "من Asana", "من Asana 40، 6 سبتمبر")]
    public void A_value_an_import_brought_says_so_cannot_be_removed_and_shows_no_unit_when_it_has_none(string code, string from, string point)
    {
        GoalMeasure measure = new(GoalMeasureKind.Number, string.Empty, 0, 80);
        UseLanguage(code);
        IRenderedComponent<GoalPage> page = Show(ProgressOf(measure, 40) with { Values = [new GoalValueRow(1, measure.AmountOf(40), null, BEGAN.AddDays(5)) { IsImported = true }] });

        Assert.EndsWith("40", Words(page.Find("#goal-current")), StringComparison.Ordinal);
        Assert.Equal(from, Words(page.Find("#goal-value-1 .goal-value-by")));
        Assert.StartsWith(point, Words(page.FindAll("#goal-line li > .sr-only")[1]), StringComparison.Ordinal);
        Assert.Empty(page.FindAll("#goal-values button"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Nothing counts towards this goal yet.")]
    [InlineData("ar", "لا شيء يُحتسب في هذا الهدف بعد.")]
    public void An_automatic_goal_nothing_counts_towards_says_so_in_place_of_a_figure(string code, string words)
    {
        UseLanguage(code);
        IRenderedComponent<GoalPage> page = Show(AVERAGED with { Current = null, Values = [] });

        Assert.Contains(words, page.Find("#goal-nothing-counts").TextContent, StringComparison.Ordinal);
        Assert.Empty(page.FindAll("#goal-current, #goal-line, #goal-progress progress"));
    }

    [Theory]
    [InlineData("en", "Average of sub-goals", "Sum of sub-goals", "Milestones of projects", "A new line begins, worked out from what is connected.")]
    [InlineData("ar", "متوسط الأهداف الفرعية", "مجموع الأهداف الفرعية", "معالم المشاريع", "يبدأ خط جديد يُحسب مما هو مرتبط بالهدف.")]
    public void An_average_takes_no_numbers_and_a_sum_takes_a_unit_and_a_target(string code, string average, string sum, string milestones, string restarting)
    {
        UseLanguage(code);
        IRenderedComponent<GoalPage> page = Show(HALFWAY);
        page.Find("#change-goal-measure-open").Click();
        Assert.Equal([average, sum, milestones], page.FindAll("#change-goal-measure-form input[id^=goal-measure-kind]").Select(choice => choice.GetAttribute("aria-label")).TakeLast(3));

        page.Find("#goal-measure-kind-SubgoalSum").Change(true);
        Assert.NotEmpty(page.Find("#goal-measure-hint").TextContent);
        page.Find("#goal-unit").Change("SAR");
        page.Find("#goal-target").Change("900");
        AssertFitsAPhone(page);
        page.Find("#change-goal-measure-form").Submit();
        page.WaitForAssertion(() => Assert.Equal([(GoalMeasureKind.SubgoalSum, "SAR", (decimal?)900m)], Measures().Select(form => (form.Kind, form.Unit, form.Target))));

        page.Find("#change-goal-measure-open").Click();
        page.Find("#goal-measure-kind-Milestones").Change(true);
        Assert.Empty(page.FindAll("#goal-unit, #goal-start, #goal-target"));
        Assert.StartsWith(restarting, Words(page.Find("#goal-line-ending")), StringComparison.Ordinal);
        page.Find("#change-goal-measure-form").Submit();
        page.WaitForAssertion(() => Assert.Equal(GoalMeasureKind.Milestones, Measures()[^1].Kind));
    }

    [Theory]
    [InlineData("en", "Projects", "Related work", "1 of 4 milestones", "No milestones yet")]
    [InlineData("ar", "المشاريع", "العمل ذو الصلة", "1 من 4", "لا توجد معالم بعد")]
    public void A_goal_from_projects_lists_what_counts_apart_from_related_work(string code, string projects, string related, string reached, string none)
    {
        UseLanguage(code);
        ConnectedWorkRow launch = new(new GoalItem(GoalItemKind.Project, 7), "Launch", "Art", ItemVisibility.Public, IsArchived: false, 30)
        {
            Counting = GoalItemCounting.Counted,
            Milestones = new ProjectMilestoneStanding(4, 1, null),
        };
        ConnectedWorkRow site = launch with { Item = new GoalItem(GoalItemKind.Project, 6), Counting = GoalItemCounting.NoMilestones, Milestones = new ProjectMilestoneStanding(0, 0, null) };
        ConnectedWorkRow roadmap = new(new GoalItem(GoalItemKind.Portfolio, 8), "Roadmap", "Art", ItemVisibility.Public, IsArchived: false, 1);
        AnswerConnections(new GoalConnections([], [launch, site, roadmap], [], HasHiddenGoals: false, HasHiddenWork: false));

        IRenderedComponent<GoalPage> page = Show(AVERAGED with { Measure = GoalMeasure.AverageOf(GoalMeasureKind.Milestones) });

        Assert.Equal((projects, related), (page.Find("#goal-projects h2").TextContent, page.Find("#connected-work h2").TextContent));
        Assert.Contains(reached, Words(page.Find("#goal-item-project-7 .goal-item-progress")), StringComparison.Ordinal);
        Assert.Empty(page.FindAll("#goal-item-project-7 .goal-counting-note"));
        Assert.Equal(none, page.Find("#goal-projects #goal-item-project-6 .goal-counting-note").TextContent);
        Assert.Single(page.FindAll("#connected-work #goal-item-portfolio-8"));
        Assert.Single(page.FindAll("#goal-weight-project-7"));
        Assert.Empty(page.FindAll("#goal-weight-portfolio-8, #connect-project"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Weight")]
    [InlineData("ar", "الوزن")]
    public void A_project_kept_out_by_its_weight_shows_it_under_related_work_to_whoever_may_set_it(string code, string weight)
    {
        UseLanguage(code);
        ConnectedWorkRow site = new(new GoalItem(GoalItemKind.Project, 6), "Site", "Art", ItemVisibility.Public, IsArchived: false, 0) { IsKeptOutByWeight = true };
        ConnectedWorkRow roadmap = new(new GoalItem(GoalItemKind.Portfolio, 8), "Roadmap", "Art", ItemVisibility.Public, IsArchived: false, 1);
        AnswerConnections(new GoalConnections([], [site, roadmap], [], HasHiddenGoals: false, HasHiddenWork: false));
        GoalProgress milestones = AVERAGED with { Measure = GoalMeasure.AverageOf(GoalMeasureKind.Milestones) };

        IRenderedComponent<GoalPage> page = Show(milestones);

        Assert.Equal(weight, page.Find("#connected-work #goal-item-project-6 .goal-weight-cell .cell-words").TextContent);
        Assert.Equal("0", page.Find("#goal-weight-project-6").GetAttribute("value"));
        Assert.Empty(page.FindAll("#goal-item-portfolio-8 .goal-weight-cell"));
        AssertFitsAPhone(page);
        page.Find("#goal-weight-project-6").Change("5");
        page.WaitForAssertion(() => Assert.Equal([(GoalItemKind.Project, 6L, 5)], Server.Sent<IGoalConnectionService, GoalItemWeightForm>(service => service.SetWeightAsync(default!, default)).Select(form => (form.Kind, form.ItemId, form.Weight))));

        Assert.Empty(Show(AVERAGED).FindAll("#connected-work .goal-weight-cell"));
        Assert.Empty(Show(milestones, canEdit: false).FindAll("#connected-work .goal-weight-cell"));
    }

    [Fact]
    public void A_sub_goal_kept_out_of_a_sum_by_its_weight_shows_it_to_whoever_may_set_it()
    {
        AnswerConnections(new GoalConnections(
            [
                new ConnectedGoalRow(DefaultServerAnswers.GOALS[1] with { Id = 2 }, 0, null, GoalItemCounting.Related),
                new ConnectedGoalRow(DefaultServerAnswers.GOALS[1] with { Id = 3 }, 1, null, GoalItemCounting.Counted),
            ], [], [], HasHiddenGoals: false, HasHiddenWork: false));
        GoalProgress sum = DOWNWARDS with { Measure = DOWNWARDS.Measure with { Kind = GoalMeasureKind.SubgoalSum } };

        IRenderedComponent<GoalPage> page = Show(sum);

        Assert.Equal("0", page.Find("#goal-weight-goal-2").GetAttribute("value"));
        Assert.Empty(page.FindAll("#goal-item-goal-3 .goal-weight-cell"));
        AssertFitsAPhone(page);
        Assert.Empty(Show(sum, canEdit: false).FindAll("#sub-goals .goal-weight-cell"));
    }

    [Theory]
    [InlineData("en", "No Delivery projects are connected yet.", "Connect Delivery project", "Connect Backlog", "Connect portfolio")]
    [InlineData("ar", "لا توجد مشاريع تسليم مرتبطة بعد.", "ربط مشروع تسليم", "ربط قائمة أعمال مؤجلة", "ربط محفظة")]
    public void A_goal_from_projects_connects_Backlogs_as_related_work(string code, string none, string delivery, string backlog, string portfolio)
    {
        UseLanguage(code);
        ConnectedWorkRow requests = new(new GoalItem(GoalItemKind.Project, 9), "Requests", "Art", ItemVisibility.Public, IsArchived: false, 1);
        AnswerConnections(new GoalConnections([], [requests], [], HasHiddenGoals: false, HasHiddenWork: false));
        Server.Answer<IGoalConnectionService, IReadOnlyList<GoalItemChoice>>(service => service.GetChoicesAsync(0, default, default), [new GoalItemChoice(5, "Ideas", "Art")]);
        IRenderedComponent<GoalPage> page = Show(AVERAGED with { Measure = GoalMeasure.AverageOf(GoalMeasureKind.Milestones) });

        Assert.Contains(none, page.Find("#goal-projects").TextContent, StringComparison.Ordinal);
        Assert.Single(page.FindAll("#connected-work #goal-item-project-9"));
        Assert.Equal(delivery, page.Find("#goal-projects #connect-deliveryproject").TextContent.Trim());
        Assert.Equal([backlog, portfolio], page.FindAll("#connected-work #connect-backlog, #connected-work #connect-portfolio").Select(button => button.TextContent.Trim()));
        page.Find("#connect-deliveryproject").Click();
        page.Find("#connect-deliveryproject-option-0").Click();
        page.Find("#connect-backlog").Click();
        page.Find("#connect-backlog-option-0").Click();

        Assert.Equal([nameof(GoalChoiceKind.DeliveryProject), nameof(GoalChoiceKind.Backlog)], Server.CallsTo<IGoalConnectionService>(service => service.GetChoicesAsync(0, default, default)).Select(call => call.Arguments[1].GetString()));
        Assert.Equal([GoalItemKind.Project, GoalItemKind.Project], Server.Sent<IGoalConnectionService, GoalItemForm>(service => service.ConnectAsync(default!, default)).Select(form => form.Kind));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Another unit, not counted", "Dropped, not counted")]
    [InlineData("ar", "وحدة أخرى، لا يُحتسب", "متروك، لا يُحتسب")]
    public void Every_sub_goal_shows_how_far_it_is_and_why_it_does_not_count_with_weights_only_in_an_average(string code, string anotherUnit, string dropped)
    {
        UseLanguage(code);
        GoalStanding hours = new(new GoalMeasure(GoalMeasureKind.Number, "hours", 0, 50), 60);
        AnswerConnections(new GoalConnections(
            [
                new ConnectedGoalRow(DefaultServerAnswers.GOALS[1] with { Id = 2 }, 1, hours, GoalItemCounting.AnotherUnit),
                new ConnectedGoalRow(DefaultServerAnswers.GOALS[1] with { Id = 3 }, 1, null, GoalItemCounting.Dropped),
            ],
            [], [], HasHiddenGoals: false, HasHiddenWork: false));

        IRenderedComponent<GoalPage> sum = Show(DOWNWARDS with { Measure = DOWNWARDS.Measure with { Kind = GoalMeasureKind.SubgoalSum } });
        Assert.Contains("120%", Words(sum.Find("#goal-item-goal-2 .goal-item-progress")), StringComparison.Ordinal);
        Assert.Equal([anotherUnit, dropped], sum.FindAll("#sub-goals .goal-counting-note").Select(note => note.TextContent));
        Assert.Empty(sum.FindAll("#goal-weight-goal-2"));
        AssertFitsAPhone(sum);

        Assert.Single(Show(AVERAGED).FindAll("#goal-weight-goal-2"));
        IRenderedComponent<GoalPage> byHand = Show(HALFWAY);
        Assert.Empty(byHand.FindAll("#goal-weight-goal-2, .goal-counting-note"));
        Assert.Empty(Show(AVERAGED with { Measure = GoalMeasure.AverageOf(GoalMeasureKind.Milestones) }).FindAll("#goal-weight-goal-2"));
    }

    /// <summary>What <paramref name="style" /> sets <paramref name="name" /> to.</summary>
    private static string PartOf(string style, string name) => style.Split(';').Single(part => part.Trim().StartsWith($"{name}:", StringComparison.Ordinal)).Split(':')[1].Trim();

    /// <summary>The value kept for an automatic goal 5 days after the one before.</summary>
    private static GoalValueRow DailyValue(int id, decimal number) => new(id, GoalMeasure.AverageOf(GoalMeasureKind.SubgoalAverage).AmountOf(number), null, BEGAN.AddDays(5 * id));

    /// <summary>The progress of a goal whose values, numbered from 1, were set 5 days apart.</summary>
    private static GoalProgress ProgressOf(GoalMeasure measure, params decimal[] numbers) => new()
    {
        Measure = measure,
        Line = 3,
        LineStartedAt = BEGAN,
        Current = numbers[^1],
        CurrentAt = BEGAN.AddDays(5 * numbers.Length),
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

    private void AnswerConnections(GoalConnections connections) => Server.Answer<IGoalConnectionService, GoalConnections>(service => service.GetConnectionsAsync(0, default), connections);

    private IReadOnlyList<GoalValueForm> Values() => Server.Sent<IGoalProgressService, GoalValueForm>(service => service.SetValueAsync(default!, default));

    private IReadOnlyList<GoalMeasureForm> Measures() => Server.Sent<IGoalProgressService, GoalMeasureForm>(service => service.SetMeasureAsync(default!, default));
}
