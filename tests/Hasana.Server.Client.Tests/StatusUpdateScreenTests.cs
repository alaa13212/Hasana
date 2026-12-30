using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Comments;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Domain.Projects;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class StatusUpdateScreenTests : LocalisedContextBase
{
    private const long LATEST = 31;
    private const long EARLIER = 30;

    private static readonly PersonSummary MONA = new(8, "Mona Al-Saud", "mona@alnoor.example");

    private readonly StubChangeFeed _feed = new();

    public StatusUpdateScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IChangeFeed>(_feed);
        Services.AddSingleton<TimeProvider>(new Microsoft.Extensions.Time.Testing.FakeTimeProvider(DefaultServerAnswers.POSTED));
        Server.Answer<IStatusUpdateService, StatusUpdateList>(service => service.GetStatusUpdatesAsync(0, default),
            new StatusUpdateList(true, Update(LATEST, StatusUpdateValue.AtRisk) with { Progress = new ProgressSnapshot(8, 5, 0, 0, 2) },
                [Update(EARLIER, StatusUpdateValue.OnTrack).Summary]));
        Server.Answer<IStatusUpdateService, StatusUpdateView>(service => service.GetStatusUpdateAsync(0, default),
            Update(EARLIER, StatusUpdateValue.OnTrack) with { Progress = new ProgressSnapshot(8, 1, 3, 1, 0) });
        Server.Answer<IStatusUpdateService, ProgressSnapshot>(service => service.GetProgressAsync(0, default), new ProgressSnapshot(9, 6, 0, 0, 1));
        Server.Answer<IStatusUpdateService, long>(service => service.PostAsync(default!, default), 32);
        Server.Answer<IStatusUpdateService>(service => service.EditAsync(default!, default));
        Server.Answer<IStatusUpdateService>(service => service.DeleteAsync(0, default));
    }

    [Theory]
    [InlineData("en", "New status update", "At risk", "Edited", "Current progress", "What's next", "Earlier updates")]
    [InlineData("ar", "تحديث حالة جديد", "معرّض للخطر", "معدّل", "التقدم الحالي", "الخطوات التالية", "التحديثات السابقة")]
    public void The_Overview_shows_the_latest_update_in_full_with_the_earlier_ones_below(
        string code, string add, string value, string edited, string current, string next, string earlier)
    {
        UseLanguage(code);

        IRenderedComponent<ProjectPage> page = ShowOverview();

        Assert.Equal(add, page.Find("#new-status-update").TextContent);
        Assert.Equal($"/projects/{DefaultServerAnswers.LAUNCH}/status-updates/new", page.Find("#new-status-update").GetAttribute("href"));
        IElement latest = page.Find($"#status-update-{LATEST}");
        Assert.Equal("Week two", latest.QuerySelector("[role=heading]")!.TextContent.Trim());
        Assert.Equal(value, latest.QuerySelector("[data-update=AtRisk]")!.TextContent);
        Assert.Equal(edited, latest.QuerySelector(".status-update-edited")!.TextContent);
        Assert.Empty(page.FindAll($"#status-update-progress-{LATEST}"));
        Assert.Equal([current, next, code == "en" ? "Comments" : "التعليقات"], latest.QuerySelectorAll("h4").Select(heading => heading.TextContent));
        Assert.Contains("<strong>shots</strong>", latest.InnerHtml);
        Assert.Equal(earlier, page.Find("#project-status-updates > h3").TextContent);
        Assert.Contains("Week one", page.Find("#status-update-history").TextContent);
        Assert.Empty(page.FindAll($"#status-update-{EARLIER}"));
        AssertFitsAPhone(page);
    }

    [Fact]
    public async Task An_update_someone_else_posts_shows_on_the_open_Overview()
    {
        IRenderedComponent<ProjectPage> page = ShowOverview();
        Server.Answer<IStatusUpdateService, StatusUpdateList>(service => service.GetStatusUpdatesAsync(0, default),
            new StatusUpdateList(true, Update(32, StatusUpdateValue.OffTrack), [Update(LATEST, StatusUpdateValue.AtRisk).Summary]));

        Server.Answer<IProjectOverviewService, ProjectOverview>(service => service.GetOverviewAsync(0, default), () => DefaultServerAnswers.LAUNCH_OVERVIEW with { });

        await page.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Project, DefaultServerAnswers.LAUNCH)));

        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#status-update-32")));
        Assert.NotEmpty(page.FindAll($"#status-update-open-{LATEST}"));
    }

    [Theory]
    [InlineData("en", "Someone else changed this status update.")]
    [InlineData("ar", "غيّر شخص آخر تحديث الحالة هذا.")]
    public void A_save_overtaken_by_another_s_is_refused_and_saving_again_replaces_theirs(string code, string told)
    {
        UseLanguage(code);
        IRenderedComponent<StatusUpdateComposerPage> page = Compose(EARLIER);
        Server.Refuse<IStatusUpdateService>(service => service.EditAsync(default!, default), Refusal.StatusUpdateChanged);
        Server.Answer<IStatusUpdateService, StatusUpdateView>(service => service.GetStatusUpdateAsync(0, default),
            Update(EARLIER, StatusUpdateValue.OnTrack) with { NextSteps = "Theirs" });
        page.Find("#status-update-title").Change("Mine");

        page.Find("#status-update-form").Submit();

        page.WaitForAssertion(() => Assert.Contains(told, page.Find("#status-update-form").TextContent));
        Server.Answer<IStatusUpdateService>(service => service.EditAsync(default!, default));
        page.Find("#status-update-form").Submit();

        page.WaitForAssertion(() => Assert.Equal(["Next", "Theirs"],
            Server.Sent<IStatusUpdateService, StatusUpdateEditForm>(service => service.EditAsync(default!, default)).Select(form => form.Previous.NextSteps)));
        Assert.Equal("Mine", page.Find("#status-update-title").GetAttribute("value"));
    }

    [Fact]
    public async Task Closing_an_earlier_update_asks_before_a_changed_comment_on_it_is_lost()
    {
        UseLanguage("en");
        StubBrowserElements elements = new();
        Services.AddSingleton<IBrowserElements>(elements);
        Server.Answer<IStatusUpdateCommentService, IReadOnlyDictionary<long, IReadOnlyList<CommentView>>>(service => service.GetCommentsAsync(default!, default),
            new Dictionary<long, IReadOnlyList<CommentView>> { [EARLIER] = [DefaultServerAnswers.COMMENTS[1] with { Markdown = "Mine" }] });
        IRenderedComponent<ProjectPage> page = ShowOverview();
        page.Find($"#status-update-open-{EARLIER}").Click();
        await page.WaitForElement("#edit-status-update-comment-2").ClickAsync();
        page.Find("#status-update-comment-edit-2").Input("Better");

        page.Find($"#status-update-open-{EARLIER}").Click();

        Assert.Equal(["status-update-comment-edit-2-leave-dialog"], elements.OpenedDialogs);
        Assert.Single(page.FindAll("#status-update-comment-edit-2"));
        page.Find("#status-update-comment-edit-2-leave").Click();
        Assert.Empty(page.FindAll($"#status-update-{EARLIER}"));
    }

    [Theory]
    [InlineData("en", "1 of 8 tasks completed", "1 of 3 milestones reached", "Late open tasks: 0")]
    [InlineData("ar", "اكتمل 1 من 8 من المهام", "تحقق 1 من 3 من المعالم", "المهام المفتوحة المتأخرة: 0")]
    public void An_earlier_update_opens_in_place_with_the_progress_it_was_posted_at_and_closes_again(string code, string tasks, string milestones, string late)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = ShowOverview();

        page.Find($"#status-update-open-{EARLIER}").Click();

        page.WaitForAssertion(() => Assert.Equal([tasks, milestones, late], page.FindAll($"#status-update-progress-{EARLIER} .sr-only, #status-update-progress-{EARLIER} > span:last-child").Select(span => span.TextContent)));
        page.Find($"#status-update-open-{EARLIER}").Click();
        page.WaitForAssertion(() => Assert.Empty(page.FindAll($"#status-update-{EARLIER}")));
    }

    [Theory]
    [InlineData("en", "No status updates yet.")]
    [InlineData("ar", "لا توجد تحديثات حالة بعد.")]
    public void A_reader_of_a_project_with_none_sees_that_and_no_button(string code, string none)
    {
        UseLanguage(code);
        Server.Answer<IStatusUpdateService, StatusUpdateList>(service => service.GetStatusUpdatesAsync(0, default), new StatusUpdateList(false, null, []));

        IRenderedComponent<ProjectPage> page = ShowOverview();

        Assert.Equal(none, page.Find("#project-status-updates p").TextContent);
        Assert.Empty(page.FindAll("#new-status-update"));
    }

    [Theory]
    [InlineData("en", "Status late")]
    [InlineData("ar", "تحديث الحالة متأخر")]
    public void A_project_that_missed_its_update_marks_its_last_status_late_or_its_lack_of_one(string code, string mark)
    {
        UseLanguage(code);
        Server.Answer<IStatusUpdateService, StatusUpdateList>(service => service.GetStatusUpdatesAsync(0, default),
            new StatusUpdateList(true, Update(LATEST, StatusUpdateValue.AtRisk), []) { IsStatusLate = true });

        IRenderedComponent<ProjectPage> page = ShowOverview();

        page.WaitForAssertion(() => Assert.Equal(mark, page.Find($"#status-update-{LATEST} .status-late").TextContent));
        Assert.Contains("badge-error", page.Find(".status-late").ClassName);

        Server.Answer<IStatusUpdateService, StatusUpdateList>(service => service.GetStatusUpdatesAsync(0, default), new StatusUpdateList(true, null, []) { IsStatusLate = true });
        IRenderedComponent<ProjectPage> none = ShowOverview();

        none.WaitForAssertion(() => Assert.Equal(mark, none.Find("#project-status-updates .status-late").TextContent));
        AssertFitsAPhone(none);
    }

    [Theory]
    [InlineData("en", "From Asana", "Former Asana user")]
    [InlineData("ar", "من Asana", "مستخدم سابق في Asana")]
    public void An_imported_update_says_so_shows_no_progress_and_names_a_Former_Asana_user_where_it_has_no_author(string code, string mark, string former)
    {
        UseLanguage(code);
        StatusUpdateView latest = Imported(LATEST);
        StatusUpdateSummary earlier = Imported(EARLIER).Summary with { Author = MONA };
        Server.Answer<IStatusUpdateService, StatusUpdateList>(service => service.GetStatusUpdatesAsync(0, default), new StatusUpdateList(true, latest, [earlier]));

        IRenderedComponent<ProjectPage> page = ShowOverview();

        page.WaitForAssertion(() => Assert.Equal(former, page.Find($"#status-update-{LATEST} .status-update-former").TextContent));
        Assert.Equal(mark, page.Find($"#status-update-{LATEST} .status-update-imported").TextContent);
        Assert.Empty(page.FindAll($"#status-update-progress-{LATEST}"));
        Assert.Equal(mark, page.Find($"#status-update-open-{EARLIER} .status-update-imported").TextContent);
        Assert.Contains("Mona Al-Saud", page.Find($"#status-update-open-{EARLIER}").TextContent);
        Assert.Empty(page.FindAll($"#status-update-open-{EARLIER} .status-update-former"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Editing_an_imported_update_shows_no_progress(string code)
    {
        UseLanguage(code);
        Server.Answer<IStatusUpdateService, StatusUpdateView>(service => service.GetStatusUpdateAsync(0, default), Imported(EARLIER));

        IRenderedComponent<StatusUpdateComposerPage> page = Compose(EARLIER);

        Assert.NotEmpty(page.FindAll("#status-update-form"));
        Assert.Empty(page.FindAll("#status-update-snapshot"));
    }

    [Fact]
    public void A_Backlog_shows_no_status_updates()
    {
        Server.Answer<IProjectService, ProjectDetail>(service => service.GetProjectAsync(default!, default), DefaultServerAnswers.LAUNCH_DETAIL with { Kind = ProjectKind.Backlog });

        Assert.Empty(ShowOverview().FindAll("#project-status-updates"));
    }

    [Fact]
    public void Whoever_may_edit_gets_an_edit_link_and_deletes_after_confirming_and_a_reader_gets_neither()
    {
        IRenderedComponent<ProjectPage> page = ShowOverview();

        page.Find($"#status-update-actions-{LATEST}-button").Click();
        Assert.Equal($"/projects/{DefaultServerAnswers.LAUNCH}/status-updates/{LATEST}/edit", page.Find($"#status-update-edit-{LATEST}").GetAttribute("href"));
        page.Find($"#status-update-delete-{LATEST}-confirm").Click();
        page.WaitForAssertion(() => Assert.Equal([LATEST], Server.Sent<IStatusUpdateService, long>(service => service.DeleteAsync(0, default))));

        Server.Answer<IStatusUpdateService, StatusUpdateList>(service => service.GetStatusUpdatesAsync(0, default),
            new StatusUpdateList(false, Update(LATEST, StatusUpdateValue.AtRisk) with { CanEdit = false }, []));
        IRenderedComponent<ProjectPage> reading = ShowOverview();

        Assert.Empty(reading.FindAll($"#status-update-actions-{LATEST}-button, #status-update-edit-{LATEST}, #status-update-delete-{LATEST}"));
    }

    [Theory]
    [InlineData("en", "New status update", "Progress saved with this update", "Post update", "On track", "At risk", "Off track", "On hold", "Complete", "Dropped")]
    [InlineData("ar", "تحديث حالة جديد", "التقدم الذي يُحفظ مع هذا التحديث", "نشر التحديث", "على المسار", "معرّض للخطر", "خارج المسار", "معلّق", "مكتمل", "متروك")]
    public void The_composer_posts_the_value_title_and_both_parts_over_a_preview_of_the_progress(
        string code, string heading, string progress, string post, string onTrack, string atRisk, string offTrack, string onHold, string complete, string dropped)
    {
        UseLanguage(code);

        IRenderedComponent<StatusUpdateComposerPage> page = Compose(null);

        Assert.Equal(heading, page.Find("h1").TextContent);
        Assert.Equal(progress, page.Find("#status-update-snapshot .field-name").TextContent);
        Assert.Contains("6", page.Find("#status-update-snapshot-facts").TextContent);
        Assert.Equal([onTrack, atRisk, offTrack, onHold, complete, dropped], page.FindAll("#status-update-value input").Select(input => input.GetAttribute("aria-label")));
        Assert.Equal(post, page.Find("#status-update-form button[type=submit]").TextContent);
        AssertFitsAPhone(page);

        page.Find("#status-update-value-OffTrack").Change(true);
        page.Find("#status-update-title").Change("Week three");
        page.Find("#status-update-current").Input("Rig **done**");
        page.Find("#status-update-next").Input("Shots");
        page.Find("#status-update-form").Submit();

        NewStatusUpdateForm sent = Assert.Single(Server.Sent<IStatusUpdateService, NewStatusUpdateForm>(service => service.PostAsync(default!, default)));
        Assert.Equal((DefaultServerAnswers.LAUNCH, StatusUpdateValue.OffTrack, "Week three", "Rig **done**", "Shots"), (sent.ProjectId, sent.Value, sent.Title, sent.CurrentProgress, sent.NextSteps));
        Assert.EndsWith(ProjectLink.OverviewPathOf(DefaultServerAnswers.LAUNCH), Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public void The_composer_asks_for_a_value_and_a_title_before_sending(string code)
    {
        UseLanguage(code);
        IRenderedComponent<StatusUpdateComposerPage> page = Compose(null);

        page.Find("#status-update-form").Submit();

        Assert.NotEmpty(page.FindAll("#status-update-value-refusal"));
        Assert.NotEmpty(page.FindAll("#status-update-title-refusal"));
        Assert.Empty(Server.Sent<IStatusUpdateService, NewStatusUpdateForm>(service => service.PostAsync(default!, default)));
        page.Find("#status-update-value-OnTrack").Change(true);
        Assert.Empty(page.FindAll("#status-update-value-refusal"));
    }

    [Theory]
    [InlineData("en", "Edit status update", "Progress when posted", "Save")]
    [InlineData("ar", "تعديل تحديث الحالة", "التقدم عند النشر", "حفظ")]
    public async Task Editing_fills_the_composer_keeps_the_frozen_progress_and_what_is_typed_and_sends_the_whole_content(string code, string heading, string progress, string save)
    {
        UseLanguage(code);
        IRenderedComponent<StatusUpdateComposerPage> page = Compose(EARLIER);

        Assert.Equal(heading, page.Find("h1").TextContent);
        Assert.Equal(progress, page.Find("#status-update-snapshot .field-name").TextContent);
        Assert.Equal(save, page.Find("#status-update-form button[type=submit]").TextContent);
        Assert.Contains("3", page.Find("#status-update-snapshot-facts").TextContent);
        Assert.True(page.Find("#status-update-value-OnTrack").HasAttribute("checked"));
        Assert.Equal("Rig **shots**", page.Find("#status-update-current").GetAttribute("value"));

        page.Find("#status-update-title").Change("Week one, again");
        await page.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Project, DefaultServerAnswers.LAUNCH)));
        page.Find("#status-update-form").Submit();

        StatusUpdateEditForm sent = Assert.Single(Server.Sent<IStatusUpdateService, StatusUpdateEditForm>(service => service.EditAsync(default!, default)));
        Assert.Equal((EARLIER, StatusUpdateValue.OnTrack, "Week one, again", "Rig **shots**", "Next"), (sent.StatusUpdateId, sent.Value, sent.Title, sent.CurrentProgress, sent.NextSteps));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public void Someone_who_may_not_post_is_told_why_and_gets_no_form(string code)
    {
        UseLanguage(code);
        Server.Answer<IStatusUpdateService, StatusUpdateList>(service => service.GetStatusUpdatesAsync(0, default), new StatusUpdateList(false, null, []));

        IRenderedComponent<StatusUpdateComposerPage> page = Compose(null);

        Assert.NotEmpty(page.FindAll("[role=alert]"));
        Assert.Empty(page.FindAll("#status-update-form"));
    }

    [Fact]
    public void An_update_that_is_gone_is_said_to_be_missing()
    {
        Server.Refuse<IStatusUpdateService>(service => service.GetStatusUpdateAsync(0, default), Refusal.UnknownStatusUpdate);

        IRenderedComponent<StatusUpdateComposerPage> page = Compose(EARLIER);

        Assert.Equal("Status update not found", page.Find("h1").TextContent);
    }

    private static StatusUpdateView Imported(long id)
    {
        StatusUpdateView update = Update(id, StatusUpdateValue.OnTrack);
        return update with { Progress = null, Summary = update.Summary with { Author = null, IsImported = true } };
    }

    private static StatusUpdateView Update(long id, StatusUpdateValue value) =>
        new(new StatusUpdateSummary(id, value, id == LATEST ? "Week two" : "Week one", MONA, DefaultServerAnswers.POSTED.AddDays(-1), id == LATEST), DefaultServerAnswers.LAUNCH, true,
            "Rig **shots**", "<p>Rig <strong>shots</strong></p>", "Next", "<p>Next</p>", null);

    private IRenderedComponent<ProjectPage> ShowOverview()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(ProjectLink.OverviewPathOf(DefaultServerAnswers.LAUNCH));
        return Render<ProjectPage>(parameters => parameters.Add(project => project.ProjectId, DefaultServerAnswers.LAUNCH));
    }

    private IRenderedComponent<StatusUpdateComposerPage> Compose(long? statusUpdateId) =>
        WaitUntilEditable(Render<StatusUpdateComposerPage>(parameters => parameters.Add(page => page.ProjectId, DefaultServerAnswers.LAUNCH).Add(page => page.StatusUpdateId, statusUpdateId)));
}
