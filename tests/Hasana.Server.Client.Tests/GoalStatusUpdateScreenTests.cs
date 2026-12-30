using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Goals;
using Hasana.Application.Likes;
using Hasana.Domain.Goals;
using Hasana.Domain.Likes;
using Hasana.Domain.Visibility;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class GoalStatusUpdateScreenTests : LocalisedContextBase
{
    private const long LATEST = 31;
    private const long EARLIER = 30;

    private static readonly GoalMeasure HOURS = new(GoalMeasureKind.Number, "hours", 0, 200);

    private static readonly GoalProgress PROGRESS = DefaultServerAnswers.NO_PROGRESS with { Measure = HOURS, Line = 3, Current = 50, CanSetValue = true };

    /// <summary>A kind of activity, the title it holds, then its sentence in English and in Arabic.</summary>
    public static readonly TheoryData<GoalActivityKind, string, string, string> ACTIVITY = new()
    {
        { GoalActivityKind.Closed, "", "closed the goal as Partly achieved", "أغلق الهدف بنتيجة «تحقق جزئيًا»" },
        { GoalActivityKind.Reopened, "", "reopened the goal", "أعاد فتح الهدف" },
        { GoalActivityKind.StatusUpdatePosted, "Week one", "posted the status update “Week one”", "نشر تحديث الحالة «Week one»" },
        { GoalActivityKind.StatusUpdateDeleted, "Week one", "deleted the status update “Week one”", "حذف تحديث الحالة «Week one»" },
        { GoalActivityKind.StatusUpdateDeleted, "", "deleted the status update “Partly achieved”", "حذف تحديث الحالة «تحقق جزئيًا»" },
    };

    public GoalStatusUpdateScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<TimeProvider>(new Microsoft.Extensions.Time.Testing.FakeTimeProvider(DefaultServerAnswers.POSTED));
        Server.Answer<IGoalProgressService, GoalProgress>(service => service.GetProgressAsync(0, default), PROGRESS);
        AnswerUpdates(new GoalStatusUpdateList(true, Update(LATEST, GoalStatus.AtRisk), [Update(EARLIER, GoalStatus.OnTrack).Summary]));
        Server.Answer<IGoalStatusUpdateService, GoalStatusUpdateView>(service => service.GetStatusUpdateAsync(0, default), Update(EARLIER, GoalStatus.OnTrack));
    }

    [Theory]
    [InlineData("en", "At risk", "Edited", "New status update", "Progress: 25%", "50 hours")]
    [InlineData("ar", "معرّض للخطر", "معدّل", "تحديث حالة جديد", "التقدم: 25%", "50 hours")]
    public void The_goals_page_shows_its_status_the_latest_update_and_the_earlier_ones(string code, string status, string edited, string add, string figure, string amount)
    {
        UseLanguage(code);
        IRenderedComponent<GoalPage> page = Show(DefaultServerAnswers.GROWTH_DETAIL with { Status = GoalStatus.AtRisk });

        Assert.Equal(status, page.Find("#goal-status [data-update=AtRisk]").TextContent.Trim());
        IElement latest = page.Find($"#goal-status-update #status-update-{LATEST}");
        Assert.Equal(("Week two", edited), (latest.QuerySelector("[role=heading]")!.TextContent.Trim(), latest.QuerySelector(".status-update-edited")!.TextContent));
        Assert.Equal((figure, amount), (Words(page.Find($"#status-update-progress-{LATEST} .sr-only")), Words(page.Find($"#status-update-progress-{LATEST} .goal-standing-amount"))));
        Assert.Empty(latest.QuerySelectorAll(".status-update-comments, textarea"));
        Assert.Equal((add, $"/goals/{DefaultServerAnswers.GROWTH}/status-updates/new"), (page.Find("#new-status-update").GetAttribute("aria-label"), page.Find("#new-status-update").GetAttribute("href")));
        AssertFitsAPhone(page);

        page.Find($"#goal-status-updates #status-update-open-{EARLIER}").Click();
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll($"#status-update-progress-{EARLIER}")));
        page.Find($"#status-update-open-{EARLIER}").Click();
        page.WaitForAssertion(() => Assert.Empty(page.FindAll($"#status-update-{EARLIER}")));
    }

    [Theory]
    [InlineData("en", "From Asana", "Former Asana user")]
    [InlineData("ar", "من Asana", "مستخدم سابق في Asana")]
    public void An_imported_update_is_marked_From_Asana_without_progress_and_one_that_names_nobody_is_by_a_former_user(string code, string mark, string author)
    {
        UseLanguage(code);
        GoalStatusUpdateView imported = Update(LATEST, GoalStatus.AtRisk) with { Progress = null };
        AnswerUpdates(new GoalStatusUpdateList(true, imported with { Summary = imported.Summary with { Author = null, IsImported = true } }, []));

        IRenderedComponent<GoalPage> page = Show(DefaultServerAnswers.GROWTH_DETAIL);

        IElement latest = page.Find($"#status-update-{LATEST}");
        Assert.Equal((mark, author), (latest.QuerySelector(".status-update-imported")!.TextContent, latest.QuerySelector(".status-update-former")!.TextContent));
        Assert.Empty(page.FindAll($"#status-update-progress-{LATEST}"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Made by the import")]
    [InlineData("ar", "أنشأه الاستيراد")]
    public void The_update_an_import_made_to_close_a_goal_names_no_former_user(string code, string made)
    {
        UseLanguage(code);
        GoalStatusUpdateView closing = Update(LATEST, GoalStatus.Achieved);
        AnswerUpdates(new GoalStatusUpdateList(true, closing with { Summary = closing.Summary with { Author = null } }, []));

        IRenderedComponent<GoalPage> page = Show(DefaultServerAnswers.GROWTH_DETAIL);

        Assert.Equal(made, page.Find($"#status-update-{LATEST} .status-update-made").TextContent);
        Assert.Empty(page.FindAll(".status-update-former, .status-update-imported"));
        AssertFitsAPhone(page);
    }

    [Fact]
    public void On_a_phone_the_latest_update_stands_before_what_the_goal_holds_and_the_earlier_ones_last()
    {
        Server.Answer<IGoalProgressService, GoalProgress>(service => service.GetProgressAsync(0, default),
            PROGRESS with { Values = [new GoalValueRow(1, HOURS.AmountOf(50), DefaultServerAnswers.HUDA, DefaultServerAnswers.POSTED)] });
        IRenderedComponent<GoalPage> page = Show(DefaultServerAnswers.GROWTH_DETAIL);

        string[] ids = page.FindAll("#goal section[class*=order-]").OrderBy(OrderOf).Select(section => section.Id!).ToArray();
        Assert.Equal(["goal-status-update", "goal-progress", "goal-progress-line"], ids.Take(3));
        Assert.Equal(["goal-status-updates", "goal-activity-section"], ids.TakeLast(2));

        static string OrderOf(IElement section) => section.ClassList.Single(name => name.StartsWith("order-", StringComparison.Ordinal));
    }

    [Fact]
    public void A_reader_who_may_not_post_sees_the_updates_but_no_way_to_change_them_and_nothing_when_there_are_none()
    {
        AnswerUpdates(new GoalStatusUpdateList(false, Update(LATEST, GoalStatus.AtRisk) with { CanEdit = false }, []));
        IRenderedComponent<GoalPage> page = Show(DefaultServerAnswers.GROWTH_DETAIL with { CanEdit = false });
        Assert.Single(page.FindAll($"#status-update-{LATEST}"));
        Assert.Empty(page.FindAll($"#new-status-update, button#goal-status, #status-update-actions-{LATEST}-button, #goal-status-updates"));

        AnswerUpdates(new GoalStatusUpdateList(false, null, []));
        Assert.Empty(Show(DefaultServerAnswers.GROWTH_DETAIL with { CanEdit = false }).FindAll("#goal-status-update"));
    }

    [Theory]
    [InlineData("en", "Close goal", "Achieved", "Partly achieved", "Missed", "Dropped")]
    [InlineData("ar", "إغلاق الهدف", "تحقق", "تحقق جزئيًا", "لم يتحقق", "متروك")]
    public async Task One_click_on_a_result_closes_the_goal(string code, string close, params string[] results)
    {
        UseLanguage(code);
        IRenderedComponent<GoalPage> page = Show(DefaultServerAnswers.GROWTH_DETAIL);
        IRenderedComponent<UndoMessage> message = Render<UndoMessage>();
        TaskCompletionSource<object?> closing = Server.Hold<IGoalStatusUpdateService>(service => service.CloseAsync(default!, default));

        Assert.Equal(results, page.OptionsOf("goal-status").TakeLast(results.Length));
        AssertFitsAPhone(page);
        page.Find("#goal-status").Click();
        Assert.Equal(close, page.Find("#goal-status-options .picker-group").TextContent);
        page.FindAll("#goal-status-options .picker-option").Single(option => option.TextContent.Trim() == results[1]).Click();

        Assert.NotEmpty(page.FindAll("#goal-status [data-update=PartlyAchieved]"));
        closing.SetResult(null);

        page.WaitForAssertion(() => Assert.Equal([(DefaultServerAnswers.GROWTH, (GoalStatus?)GoalStatus.PartlyAchieved)],
            Server.Sent<IGoalStatusUpdateService, GoalClosingForm>(service => service.CloseAsync(default!, default)).Select(form => (form.GoalId, form.Result))));
        await message.WaitForElement("#undo-button").ClickAsync();
        message.WaitForAssertion(() => Assert.Equal([DefaultServerAnswers.GROWTH], Server.Sent<IGoalStatusUpdateService, long>(service => service.ReopenAsync(0, default))));
    }

    [Theory]
    [InlineData("en", "Reopen goal", "Partly achieved", "This update is deleted for good, and the goal reopens.")]
    [InlineData("ar", "إعادة فتح الهدف", "تحقق جزئيًا", "يُحذف هذا التحديث نهائيًا، ويُعاد فتح الهدف.")]
    public void A_closed_goal_offers_reopening_in_place_of_new_updates_and_locks_what_progress_counts(string code, string reopen, string result, string deleting)
    {
        UseLanguage(code);
        AnswerClosed();
        IRenderedComponent<GoalPage> page = Show(DefaultServerAnswers.GROWTH_DETAIL with { Status = GoalStatus.PartlyAchieved, IsClosed = true });

        Assert.Equal(result, page.Find($"#status-update-{LATEST} [role=heading]").TextContent.Trim());
        Assert.Empty(page.FindAll("#new-status-update, #goal-value, #change-goal-measure-open, #sub-goals .dialog-link, #connected-work .dialog-link"));
        Assert.Equal(2, page.FindAll("button#goal-name, button#goal-period").Count);
        page.Find($"#status-update-actions-{LATEST}-button").Click();
        Assert.Contains(deleting, page.Markup, StringComparison.Ordinal);
        AssertFitsAPhone(page);
        Assert.Equal([reopen], page.OptionsOf("goal-status"));

        page.Pick("goal-status", 0);

        page.WaitForAssertion(() => Assert.Equal([DefaultServerAnswers.GROWTH], Server.Sent<IGoalStatusUpdateService, long>(service => service.ReopenAsync(0, default))));
    }

    [Theory]
    [InlineData("en", "Current value (hours)", "On track", "At risk", "Off track")]
    [InlineData("ar", "القيمة الحالية (hours)", "على المسار", "معرّض للخطر", "خارج المسار")]
    public void A_new_update_offers_the_open_statuses_and_the_current_value_and_goes_back_to_the_goal(string code, string number, params string[] statuses)
    {
        UseLanguage(code);
        IRenderedComponent<GoalStatusUpdateComposerPage> page = Compose(null);
        Assert.Equal(statuses, page.FindAll("#status-update-value input").Select(choice => choice.GetAttribute("aria-label")));
        Assert.Equal((number, "50"), (Words(page.Find("label[for=status-update-number]")), page.Find("#status-update-number").GetAttribute("value")));
        AssertFitsAPhone(page);

        page.Find("#status-update-form").Submit();
        Assert.Empty(Posted());
        page.Find("#status-update-value-OnTrack").Change(true);
        page.Find("#status-update-title").Change("Week three");
        page.Find("#status-update-number").Change("٦٠");
        page.Find("#status-update-form").Submit();

        page.WaitForAssertion(() => Assert.Equal([(DefaultServerAnswers.GROWTH, (GoalStatus?)GoalStatus.OnTrack, "Week three", 3, (decimal?)60)],
            Posted().Select(form => (form.GoalId, form.Value, form.Title, form.Line, form.Number))));
        Assert.EndsWith(GoalLink.PathOf(DefaultServerAnswers.GROWTH), Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
    }

    [Fact]
    public void A_value_left_as_it_is_is_not_sent_and_a_goal_without_a_measure_or_an_automatic_one_asks_for_none()
    {
        IRenderedComponent<GoalStatusUpdateComposerPage> page = Compose(null);
        page.Find("#status-update-value-OnTrack").Change(true);
        page.Find("#status-update-title").Change("Week three");
        page.Find("#status-update-form").Submit();
        page.WaitForAssertion(() => Assert.Null(Assert.Single(Posted()).Number));

        Server.Answer<IGoalProgressService, GoalProgress>(service => service.GetProgressAsync(0, default), DefaultServerAnswers.NO_PROGRESS);
        Assert.Empty(Compose(null).FindAll("#status-update-number"));
        Server.Answer<IGoalProgressService, GoalProgress>(service => service.GetProgressAsync(0, default), PROGRESS with { Measure = GoalMeasure.AverageOf(GoalMeasureKind.SubgoalAverage) });
        Assert.Empty(Compose(null).FindAll("#status-update-number"));
    }

    [Theory]
    [InlineData("en", "This goal is closed. Reopen it first.", "Only those who may change this goal")]
    [InlineData("ar", "هذا الهدف مغلق. أعد فتحه أولًا.", "لا ينشر تحديثات حالة هذا الهدف")]
    public void Whoever_may_not_post_reads_why(string code, string closed, string notAllowed)
    {
        UseLanguage(code);
        AnswerUpdates(new GoalStatusUpdateList(false, null, []));
        Assert.Contains(notAllowed, Compose(null).Markup, StringComparison.Ordinal);

        Server.Answer<IGoalService, GoalDetail>(service => service.GetGoalAsync(0, default), DefaultServerAnswers.GROWTH_DETAIL with { IsClosed = true });
        IRenderedComponent<GoalStatusUpdateComposerPage> page = Compose(null);
        Assert.Contains(closed, page.Markup, StringComparison.Ordinal);
        Assert.Empty(page.FindAll("#status-update-form"));
        Assert.Equal(GoalLink.PathOf(DefaultServerAnswers.GROWTH), page.Find("#status-update-cancel").GetAttribute("href"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Leaving_the_form_goes_back_to_the_goal_it_was_opened_from_or_opens_the_goal(bool isOpenedFromGoal)
    {
        StubBrowserDocument document = new() { HasPageBefore = isOpenedFromGoal };
        Services.AddSingleton<IBrowserDocument>(document);
        IRenderedComponent<GoalStatusUpdateComposerPage> page = Compose(null);
        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();
        string opened = navigation.Uri;

        page.Find("#status-update-cancel").Click();

        Assert.Equal(GoalLink.PathOf(DefaultServerAnswers.GROWTH), Assert.Single(document.BackPaths));
        Assert.Equal(isOpenedFromGoal ? opened : navigation.ToAbsoluteUri(GoalLink.PathOf(DefaultServerAnswers.GROWTH)).AbsoluteUri, navigation.Uri);
    }

    [Theory]
    [InlineData("en", "Saving with this status reopens the goal.")]
    [InlineData("ar", "الحفظ بهذه الحالة يعيد فتح الهدف.")]
    public void Editing_the_closing_update_offers_every_status_and_warns_that_an_open_one_reopens_the_goal(string code, string warning)
    {
        UseLanguage(code);
        AnswerClosed();
        IRenderedComponent<GoalStatusUpdateComposerPage> page = Compose(LATEST);
        Assert.Equal(7, page.FindAll("#status-update-value input").Count);
        Assert.Single(page.FindAll("#status-update-snapshot-facts"));
        Assert.Empty(page.FindAll("#status-update-reopens, #status-update-number"));

        page.Find("#status-update-value-OffTrack").Change(true);
        Assert.Equal(warning, page.Find("#status-update-reopens").TextContent);
        page.Find("#status-update-value-Missed").Change(true);
        Assert.Empty(page.FindAll("#status-update-reopens"));
        AssertFitsAPhone(page);
        page.Find("#status-update-form").Submit();

        page.WaitForAssertion(() => Assert.Equal([(LATEST, (GoalStatus?)GoalStatus.Missed, string.Empty, GoalStatus.PartlyAchieved)],
            Server.Sent<IGoalStatusUpdateService, GoalStatusUpdateEditForm>(service => service.EditAsync(default!, default)).Select(form => (form.StatusUpdateId, form.Value, form.Title, form.Previous.Value))));
    }

    [Fact]
    public void An_update_is_liked_and_deleted_from_the_goals_page()
    {
        IRenderedComponent<GoalPage> page = Show(DefaultServerAnswers.GROWTH_DETAIL);

        page.Find($"#like-status-update-{LATEST}").Click();
        page.Find($"#status-update-actions-{LATEST}-button").Click();
        page.Find($"#status-update-delete-{LATEST}-confirm").Click();

        page.WaitForAssertion(() => Assert.Equal([LATEST], Server.Sent<IGoalStatusUpdateService, long>(service => service.DeleteAsync(0, default))));
        LikeForm like = Assert.Single(Server.Sent<ILikeService, LikeForm>(service => service.SetLikeAsync(default!, default)));
        Assert.Equal((LikedKind.GoalStatusUpdate, LATEST, true), (like.Kind, like.ItemId, like.IsLiked));
    }

    [Theory]
    [MemberData(nameof(ACTIVITY))]
    public void The_activity_tells_of_updates_and_closing(GoalActivityKind kind, string title, string words, string arabicWords)
    {
        GoalActivityView entry = new(DefaultServerAnswers.HUDA.AsActor(), DefaultServerAnswers.POSTED, kind) { Status = GoalStatus.PartlyAchieved, StatusUpdateTitle = title };
        foreach ((string code, string expected) in new[] { ("en", words), ("ar", arabicWords) })
        {
            UseLanguage(code);
            Assert.Equal($"{DefaultServerAnswers.HUDA.Name} {expected}", Words(Show(DefaultServerAnswers.GROWTH_DETAIL with { LatestActivity = [entry] }).Find("#goal-activity .activity-text")));
        }
    }

    [Theory]
    [InlineData("en", "Missed")]
    [InlineData("ar", "لم يتحقق")]
    public void The_goals_list_sub_goals_and_parents_show_their_status(string code, string status)
    {
        UseLanguage(code);
        GoalSummary goal = new(90, "Triage daily", null, null, DefaultServerAnswers.HUDA, DefaultServerAnswers.GROWTH_DETAIL.Period, false, ItemVisibility.Public) { Status = GoalStatus.Missed, IsClosed = true };
        Server.Answer<IGoalService, GoalList>(service => service.GetGoalsAsync(default!, default), DefaultServerAnswers.GoalsAtTop(goal));
        Server.Answer<IGoalConnectionService, GoalConnections>(service => service.GetConnectionsAsync(0, default), new GoalConnections([new ConnectedGoalRow(goal, 1, null, GoalItemCounting.Related)], [], [goal], false, false));

        IRenderedComponent<GoalsPage> list = Render<GoalsPage>(parameters => parameters.Add(page => page.List, "organisation"));
        list.WaitForAssertion(() => Assert.Equal(status, list.Find("#goals [data-update=Missed]").TextContent));
        AssertFitsAPhone(list);
        IRenderedComponent<GoalPage> page = Show(DefaultServerAnswers.GROWTH_DETAIL);
        Assert.Equal([status, status], page.FindAll("#sub-goals .is-table-only [data-update=Missed], #parent-goals [data-update=Missed]").Select(badge => badge.TextContent));
        AssertFitsAPhone(page);
    }

    private static GoalStatusUpdateView Update(long id, GoalStatus value) =>
        new(new GoalStatusUpdateSummary(id, value, id == LATEST ? "Week two" : "Week one", DefaultServerAnswers.HUDA, DefaultServerAnswers.POSTED, IsEdited: id == LATEST), DefaultServerAnswers.GROWTH, true, "Now", "<p>Now</p>",
            "Next", "<p>Next</p>", new GoalStanding(HOURS, 50));

    /// <summary>The text of <paramref name="element" /> as it reads, without the marks that isolate its parts.</summary>
    private static string Words(IElement element) => Flat(element.TextContent.Replace("\u2068", "").Replace("\u2069", "")).Trim();

    private void AnswerUpdates(GoalStatusUpdateList updates) => Server.Answer<IGoalStatusUpdateService, GoalStatusUpdateList>(service => service.GetStatusUpdatesAsync(0, default), updates);

    /// <summary>Answers with a goal closed as Partly achieved by an update without a title.</summary>
    private void AnswerClosed()
    {
        GoalStatusUpdateView closing = Update(LATEST, GoalStatus.PartlyAchieved) with { IsClosing = true };
        closing = closing with { Summary = closing.Summary with { Title = string.Empty } };
        AnswerUpdates(new GoalStatusUpdateList(false, closing, []));
        Server.Answer<IGoalStatusUpdateService, GoalStatusUpdateView>(service => service.GetStatusUpdateAsync(0, default), closing);
        Server.Answer<IGoalProgressService, GoalProgress>(service => service.GetProgressAsync(0, default), PROGRESS with { CanSetValue = false });
    }

    private IRenderedComponent<GoalPage> Show(GoalDetail goal)
    {
        Server.Answer<IGoalService, GoalDetail>(service => service.GetGoalAsync(0, default), goal);
        return Render<GoalPage>(parameters => parameters.Add(page => page.GoalId, DefaultServerAnswers.GROWTH));
    }

    private IRenderedComponent<GoalStatusUpdateComposerPage> Compose(long? updateId) =>
        Render<GoalStatusUpdateComposerPage>(parameters => parameters.Add(page => page.GoalId, DefaultServerAnswers.GROWTH).Add(page => page.StatusUpdateId, updateId));

    private IReadOnlyList<NewGoalStatusUpdateForm> Posted() => Server.Sent<IGoalStatusUpdateService, NewGoalStatusUpdateForm>(service => service.PostAsync(default!, default));
}
