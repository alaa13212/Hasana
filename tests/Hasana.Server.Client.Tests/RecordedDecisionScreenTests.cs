using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Decisions;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Sections;
using Hasana.Application.Settings;
using Hasana.Application.Teams;
using Hasana.Application.Tasks;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class RecordedDecisionScreenTests : LocalisedContextBase
{
    private static readonly PersonSummary SARA = new(9, "Sara Nasser", "sara@alnoor.example");

    private static readonly RecordedDecisionTaskView HERO = new(31, "Sketch the hero", WorkStatus.ToDo);

    private static readonly RecordedDecisionSummary SHIP = new(5, DefaultServerAnswers.LAUNCH, "Ship in May", new DateOnly(2026, 12, 7), [SARA], FirstTask: HERO, TaskCount: 3);

    private static readonly RecordedDecisionSummary MASCOT = new(6, DefaultServerAnswers.LAUNCH, "Add a mascot", new DateOnly(2026, 12, 1), [], SARA, DefaultServerAnswers.POSTED);

    private static readonly RecordedDecisionView SHIP_VIEW = new(SHIP, "Launch", true, "**Budget**", "<p><strong>Budget</strong></p>",
        [HERO, RecordedDecisionTaskView.Private], [],
        new RecordedDecisionHistory(
            [new RecordedDecisionChangeView(2, RecordedDecisionChangeKind.Edited, SARA, DefaultServerAnswers.POSTED, "Ship in April", true, new DateOnly(2026, 12, 6), ["Sara Nasser"], null,
                [RecordedDecisionTaskView.Private], [HERO])],
            HasMore: true),
        2);

    public RecordedDecisionScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IChangeFeed>(new StubChangeFeed());
        Services.AddSingleton<TimeProvider>(new FakeTimeProvider(DefaultServerAnswers.POSTED));
        AnswerDecisions(new ProjectDecisions([ProjectDecisionEntry.From(SHIP)], [MASCOT], [SARA], false, 3, true, true));
        Server.Answer<IRecordedDecisionService, RecordedDecisionView>(service => service.GetAsync(0, default), SHIP_VIEW);
        Server.Answer<IRecordedDecisionService, RecordedDecisionHistory>(service => service.GetHistoryAsync(default!, default),
            new RecordedDecisionHistory([new RecordedDecisionChangeView(1, RecordedDecisionChangeKind.Recorded, SARA, DefaultServerAnswers.POSTED)], false));
        Server.Answer<IRecordedDecisionService, string>(service => service.GetWhyBeforeAsync(0, default), "<p>Cheaper</p>");
        Server.Answer<IRecordedDecisionService, long>(service => service.RecordAsync(default!, default), 7L);
        Server.Answer<IRecordedDecisionService>(service => service.EditAsync(default!, default));
        Server.Answer<IRecordedDecisionService>(service => service.WithdrawAsync(0, default));
    }

    [Theory]
    [InlineData("en", "Record a decision", "Recorded", "Withdrawn (3)", "Withdrawn by", "+2 more")]
    [InlineData("ar", "تسجيل قرار", "مسجَّل", "المسحوبة (3)", "سحبه", "و2 أخرى")]
    public void The_tab_lists_a_Recorded_decision_with_its_tag_and_linked_tasks_and_folds_the_withdrawn_in_the_interface_language(string code, string record, string tag, string withdrawn, string withdrawnBy,
        string more)
    {
        UseLanguage(code);

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Equal(record, page.Find("#record-decision-open").TextContent.Trim());
        Assert.Equal("Ship in May", page.Find("#recorded-decision-open-5").TextContent.Trim());
        Assert.Contains("Sara Nasser", page.Find("#recorded-decision-5").TextContent);
        Assert.Equal(tag, page.Find("#recorded-decision-5 .decision-tag").TextContent.Trim());
        Assert.Contains(withdrawn, page.Find("#decisions-withdrawn").TextContent);
        Assert.Contains(withdrawnBy + " Sara Nasser", page.Find("#withdrawn-decisions").TextContent);
        string source = page.Find("#recorded-decision-source-5").TextContent;
        Assert.Contains("Sketch the hero", source);
        Assert.Contains(more, source);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Private task")]
    [InlineData("ar", "مهمة خاصة")]
    public void A_Recorded_decision_linking_only_tasks_the_reader_may_not_read_names_its_source_a_private_task(string code, string privateTask)
    {
        UseLanguage(code);
        AnswerDecisions(new ProjectDecisions([ProjectDecisionEntry.From(SHIP with { FirstTask = RecordedDecisionTaskView.Private, TaskCount = 1 })], [], [SARA], false, 0, false, true));

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Equal(privateTask, page.Find("#recorded-decision-source-5").TextContent.Trim());
        Assert.Empty(page.FindAll("#recorded-decision-source-5 button"));
    }

    [Theory]
    [InlineData("en", "Deleted task")]
    [InlineData("ar", "مهمة محذوفة")]
    public void A_Recorded_decision_linking_a_deleted_task_names_its_source_a_deleted_task(string code, string deletedTask)
    {
        UseLanguage(code);
        AnswerDecisions(new ProjectDecisions([ProjectDecisionEntry.From(SHIP with { FirstTask = RecordedDecisionTaskView.Deleted, TaskCount = 1 })], [], [SARA], false, 0, false, true));

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Equal(deletedTask, page.Find("#recorded-decision-source-5").TextContent.Trim());
        Assert.Empty(page.FindAll("#recorded-decision-source-5 button"));
    }

    [Theory]
    [InlineData("en", "Deleted task", "Private task", "Unlinked:", "1 deleted tasks stay linked.", "1 private tasks stay linked.")]
    [InlineData("ar", "مهمة محذوفة", "مهمة خاصة", "فُكّ ربطها:", "تبقى 1 من المهام المحذوفة مرتبطة.", "تبقى 1 من المهام الخاصة مرتبطة.")]
    public void A_deleted_linked_task_shows_as_deleted_apart_from_a_private_one_in_the_details_its_history_and_the_edit(string code, string deletedTask, string privateTask, string unlinked,
        string deletedKept, string privateKept)
    {
        UseLanguage(code);
        Server.Answer<IRecordedDecisionService, RecordedDecisionView>(service => service.GetAsync(0, default), SHIP_VIEW with
        {
            Tasks = [HERO, RecordedDecisionTaskView.Private, RecordedDecisionTaskView.Deleted],
            History = new RecordedDecisionHistory(
                [new RecordedDecisionChangeView(2, RecordedDecisionChangeKind.Edited, SARA, DefaultServerAnswers.POSTED, "Ship in April", true, new DateOnly(2026, 12, 6), ["Sara Nasser"], null,
                    [], [RecordedDecisionTaskView.Deleted])],
                HasMore: false),
        });
        IRenderedComponent<ProjectPage> page = Show();

        page.Find("#recorded-decision-open-5").Click();

        page.WaitForAssertion(() => Assert.Equal("Ship in May", page.Find("#recorded-decision-details-what").TextContent.Trim()));
        IReadOnlyList<string> tasks = page.FindAll("#recorded-decision-details-tasks li").Select(item => item.TextContent.Trim()).ToList();
        Assert.Equal(["Sketch the hero", privateTask, deletedTask], tasks);
        Assert.Contains(unlinked + " " + deletedTask, page.Find("#recorded-decision-details-change-2").TextContent);
        AssertFitsAPhone(page);

        page.Find("#recorded-decision-details-edit-open").Click();

        Assert.Equal(deletedKept, page.WaitForElement("#recorded-decision-details-edit-fields-deleted-tasks").TextContent.Trim());
        Assert.Equal(privateKept, page.Find("#recorded-decision-details-edit-fields-private-tasks").TextContent.Trim());
    }

    [Theory]
    [InlineData("en", "Show more withdrawn")]
    [InlineData("ar", "عرض المزيد من المسحوبة")]
    public void More_withdrawn_decisions_are_asked_for_a_page_at_a_time(string code, string more)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = Show();

        IElement button = page.Find("#decisions-withdrawn-more");
        Assert.Equal(more, button.TextContent.Trim());
        button.Click();

        page.WaitForAssertion(() => Assert.Equal(2, Server.Sent<IProjectDecisionsService, ProjectDecisionsQuery>(service => service.GetAsync(default!, default))[^1].WithdrawnPages));
    }

    [Theory]
    [InlineData("en", "Source task")]
    [InlineData("ar", "المهمة المصدر")]
    public void A_reader_who_may_not_change_the_project_sees_no_Record_button(string code, string source)
    {
        UseLanguage(code);
        AnswerDecisions(new ProjectDecisions([ProjectDecisionEntry.From(SHIP)], [], [SARA], false, 0, false, false));

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Empty(page.FindAll("#record-decision-open"));
        Assert.Contains(source, page.FindAll(".decision-table th").Select(heading => heading.TextContent.Trim()));
    }

    [Theory]
    [InlineData("en", "Record a decision", "Mention")]
    [InlineData("ar", "تسجيل قرار", "إشارة")]
    public void Recording_sends_what_was_typed_with_today_as_the_date_and_reads_the_tab_again(string code, string title, string mention)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = Show();
        int reads = Server.Sent<IProjectDecisionsService, ProjectDecisionsQuery>(service => service.GetAsync(default!, default)).Count;

        page.Find("#record-decision-open").Click();

        Assert.Equal(title, page.Find("#record-decision-title").TextContent.Trim());
        Assert.Equal(mention, page.Find("#record-decision-fields-why-field .editor-bar #record-decision-fields-why-mention-open").TextContent.Trim());
        page.WaitForElement("#record-decision-fields-date");
        page.Find("#record-decision-fields-what").Change("Print on recycled paper");
        page.Find("#record-decision-form").Submit();

        page.WaitForAssertion(() => Assert.Single(Server.Sent<IRecordedDecisionService, RecordDecisionForm>(service => service.RecordAsync(default!, default))));
        RecordDecisionForm sent = Server.Sent<IRecordedDecisionService, RecordDecisionForm>(service => service.RecordAsync(default!, default))[0];
        Assert.Equal((DefaultServerAnswers.LAUNCH, "Print on recycled paper", (DateOnly?)new DateOnly(2026, 12, 8)), (sent.ProjectId, sent.What, sent.DecidedOn));
        page.WaitForAssertion(() => Assert.True(Server.Sent<IProjectDecisionsService, ProjectDecisionsQuery>(service => service.GetAsync(default!, default)).Count > reads));
    }

    [Theory]
    [InlineData("en", "Private task", "edited it", "Before the edit:", "Edit", "Linked:", "Unlinked:")]
    [InlineData("ar", "مهمة خاصة", "عدّله", "قبل التعديل:", "تعديل", "رُبطت:", "فُكّ ربطها:")]
    public void Opening_one_shows_why_its_tasks_and_its_history_with_what_an_edit_changed(string code, string privateTask, string edited, string before, string edit, string linked, string unlinked)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = Show();

        page.Find("#recorded-decision-open-5").Click();

        page.WaitForAssertion(() => Assert.Equal("Ship in May", page.Find("#recorded-decision-details-what").TextContent.Trim()));
        Assert.Contains("<strong>Budget</strong>", page.Find("#recorded-decision-details-why").InnerHtml);
        Assert.Equal("Sketch the hero", page.Find("#recorded-decision-details-open-31").TextContent.Trim());
        Assert.Contains(privateTask, page.Find("#recorded-decision-details-tasks").TextContent);
        string history = page.Find("#recorded-decision-details-history").TextContent;
        Assert.Contains(edited, history);
        Assert.Contains(before, history);
        Assert.Contains("Ship in April", history);
        string change = page.Find("#recorded-decision-details-change-2").TextContent;
        Assert.Contains(linked + " " + privateTask, change);
        Assert.Contains(unlinked + " Sketch the hero", change);
        Assert.Equal(edit, page.Find("#recorded-decision-details-edit-open").TextContent.Trim());
        AssertFitsAPhone(page);
    }

    [Fact]
    public void An_earlier_why_and_earlier_changes_are_read_only_when_asked_for()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = Show();
        page.Find("#recorded-decision-open-5").Click();
        page.WaitForElement("#recorded-decision-details-history");
        Assert.Empty(Server.Sent<IRecordedDecisionService, long>(service => service.GetWhyBeforeAsync(0, default)));
        Assert.DoesNotContain("Cheaper", page.Find("#recorded-decision-details-history").TextContent);

        page.Find("#recorded-decision-details-why-before-2").Click();
        page.Find("#recorded-decision-details-history-more").Click();

        page.WaitForAssertion(() => Assert.Contains("Cheaper", page.Find("#recorded-decision-details-change-2").InnerHtml));
        Assert.Equal([2L], Server.Sent<IRecordedDecisionService, long>(service => service.GetWhyBeforeAsync(0, default)));
        page.WaitForAssertion(() => Assert.Contains("recorded it", page.Find("#recorded-decision-details-history").TextContent));
        Assert.Equal(2L, Server.Sent<IRecordedDecisionService, RecordedDecisionHistoryQuery>(service => service.GetHistoryAsync(default!, default))[0].BeforeChangeId);
        Assert.Empty(page.FindAll("#recorded-decision-details-history-more"));
    }

    [Theory]
    [InlineData("en", "Withdraw")]
    [InlineData("ar", "سحب")]
    public void Withdrawing_from_the_details_sends_it(string code, string withdraw)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = Show();
        page.Find("#recorded-decision-open-5").Click();

        IElement button = page.WaitForElement("#recorded-decision-details-withdraw");
        Assert.Equal(withdraw, button.TextContent.Trim());
        button.Click();

        page.WaitForAssertion(() => Assert.Equal([SHIP.Id], Server.Sent<IRecordedDecisionService, long>(service => service.WithdrawAsync(0, default))));
    }

    [Theory]
    [InlineData("en", "Someone else changed this decision")]
    [InlineData("ar", "غيّر شخص آخر هذا القرار")]
    public void A_save_over_a_newer_change_is_refused_once_and_the_next_save_replaces_it(string code, string refused)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = Show();
        page.Find("#recorded-decision-open-5").Click();
        page.WaitForElement("#recorded-decision-details-edit-open").Click();
        Server.Answer<IRecordedDecisionService, RecordedDecisionView>(service => service.GetAsync(0, default), SHIP_VIEW with { LatestChangeId = 9 });
        Server.Refuse<IRecordedDecisionService>(service => service.EditAsync(default!, default), Refusal.RecordedDecisionChanged);

        page.WaitForElement("#recorded-decision-details-edit-fields-what").Change("Ship in July");
        page.Find("#recorded-decision-details-edit").Submit();

        page.WaitForAssertion(() => Assert.Contains(refused, page.Find("#recorded-decision-details-edit").TextContent));
        Assert.Equal("Ship in July", page.Find("#recorded-decision-details-edit-fields-what").GetAttribute("value"));
        Server.Answer<IRecordedDecisionService>(service => service.EditAsync(default!, default));
        page.Find("#recorded-decision-details-edit").Submit();
        page.WaitForAssertion(() => Assert.Equal([2L, 9L], Server.Sent<IRecordedDecisionService, RecordedDecisionEditForm>(service => service.EditAsync(default!, default)).Select(form => form.SeenChangeId)));
    }

    [Theory]
    [InlineData("en", "Recorded decisions", "Record a decision", "Project")]
    [InlineData("ar", "القرارات المسجَّلة", "تسجيل قرار", "المشروع")]
    public void The_Task_pane_lists_its_Recorded_decisions_and_records_one_linking_it_on_the_viewed_project_first(string code, string heading, string record, string project)
    {
        UseLanguage(code);
        Server.Answer<IRecordedDecisionService, IReadOnlyList<RecordedDecisionSummary>>(service => service.GetForTaskAsync(0, default), [SHIP, MASCOT]);
        AnswerTask(Task([new TaskHomeView(DefaultServerAnswers.LAUNCH, "Launch", null, null, true), new TaskHomeView(DefaultServerAnswers.IDEAS, "Ideas", null, null, true)]));

        IRenderedComponent<TaskPane> pane = ShowPane(DefaultServerAnswers.IDEAS);

        Assert.Equal(heading, pane.Find("#task-recorded-decisions h3").TextContent.Trim());
        Assert.Equal(["Ship in May", "Add a mascot"], pane.FindAll("#task-recorded-decision-list button[id^=task-recorded-decision-]").Select(button => button.TextContent.Trim()));
        Assert.Contains("line-through", pane.Find("#task-recorded-decision-6").ClassList);
        Assert.Equal(record, pane.Find("#task-record-decision-open").TextContent.Trim());
        Assert.Contains(project, pane.Find("#task-record-decision").TextContent);
        Assert.Equal(["Ideas", "Launch"], pane.FindAll("#task-record-decision-project option").Select(option => option.TextContent.Trim()));
        Assert.Contains("Ship feature", pane.Find("#task-record-decision-fields-tasks").TextContent);
        AssertFitsAPhone(pane);

        pane.Find("#task-record-decision-open").Click();
        pane.WaitForElement("#task-record-decision-fields-date");
        pane.Find("#task-record-decision-fields-what").Change("Ship in June");
        pane.Find("#task-record-decision-form").Submit();
        pane.WaitForAssertion(() => Assert.Single(Server.Sent<IRecordedDecisionService, RecordDecisionForm>(service => service.RecordAsync(default!, default))));
        RecordDecisionForm sent = Server.Sent<IRecordedDecisionService, RecordDecisionForm>(service => service.RecordAsync(default!, default))[0];
        Assert.Equal(DefaultServerAnswers.IDEAS, sent.ProjectId);
        Assert.Equal([1L], sent.TaskIds);
    }

    [Theory]
    [InlineData("en", "Recorded decisions")]
    [InlineData("ar", "القرارات المسجَّلة")]
    public void A_task_the_reader_may_not_change_shows_no_section_until_a_decision_links_it(string code, string heading)
    {
        UseLanguage(code);
        AnswerTask(Task([new TaskHomeView(DefaultServerAnswers.LAUNCH, "Launch", null, null, false)]));
        Assert.Empty(ShowPane(DefaultServerAnswers.LAUNCH).FindAll("#task-recorded-decisions"));

        Server.Answer<IRecordedDecisionService, IReadOnlyList<RecordedDecisionSummary>>(service => service.GetForTaskAsync(0, default), [SHIP]);
        IRenderedComponent<TaskPane> pane = ShowPane(DefaultServerAnswers.LAUNCH);
        pane.WaitForAssertion(() => Assert.Single(pane.FindAll("#task-recorded-decision-5")));
        Assert.Equal(heading, pane.Find("#task-recorded-decisions h3").TextContent.Trim());
        Assert.Empty(pane.FindAll("#task-record-decision-open"));
    }

    [Fact]
    public void The_Task_pane_reads_who_can_be_named_only_when_the_record_dialog_opens_and_shows_its_refusal_there()
    {
        UseLanguage("en");
        Server.Refuse<ITeamService, IReadOnlyList<PersonSummary>>(service => service.GetPeopleAsync(default), Refusal.NotWorkspaceAdmin);
        AnswerTask(Task([new TaskHomeView(DefaultServerAnswers.LAUNCH, "Launch", null, null, true)]));

        IRenderedComponent<TaskPane> pane = ShowPane(DefaultServerAnswers.LAUNCH);

        Assert.Single(pane.FindAll("#task-recorded-decisions"));
        Assert.Empty(Server.CallsTo<ITeamService>(service => service.GetPeopleAsync(default)));
        pane.Find("#task-record-decision-open").Click();
        pane.WaitForAssertion(() => Assert.NotEmpty(pane.FindAll("#task-record-decision [role=alert]")));
        Assert.Equal("Ship feature", pane.Find("#task-name").GetAttribute("value"));
    }

    [Theory]
    [InlineData("en", "recorded the decision “Ship in May”", "withdrew the decision “Ship in May”", "reinstated the decision “Ship in May”")]
    [InlineData("ar", "سجّل القرار «Ship in May»", "سحب القرار «Ship in May»", "أعاد اعتماد القرار «Ship in May»")]
    public void The_Project_activity_tells_of_recording_withdrawing_and_reinstating(string code, string recorded, string withdrawn, string reinstated)
    {
        UseLanguage(code);
        ProjectActivityView[] activity = [ActivityOf(ProjectActivityKind.DecisionReinstated), ActivityOf(ProjectActivityKind.DecisionWithdrawn), ActivityOf(ProjectActivityKind.DecisionRecorded)];
        Server.Answer<IProjectOverviewService, ProjectOverview>(service => service.GetOverviewAsync(0, default), DefaultServerAnswers.LAUNCH_OVERVIEW with { Activity = activity });

        IRenderedComponent<ProjectPage> page = Show(ProjectLink.OVERVIEW_VIEW);

        IReadOnlyList<string> entries = page.FindAll("#project-activity li").Select(entry => entry.TextContent).ToList();
        Assert.Contains(reinstated, entries[0]);
        Assert.Contains(withdrawn, entries[1]);
        Assert.Contains(recorded, entries[2]);
    }

    private static ProjectActivityView ActivityOf(ProjectActivityKind kind) =>
        new(SARA, DefaultServerAnswers.POSTED, kind, null, null) { ToLabelOrName = "Ship in May" };

    private static TaskDetail Task(IReadOnlyList<TaskHomeView> homes) => new(
        Id: 1,
        ProjectId: DefaultServerAnswers.LAUNCH,
        ProjectName: "Launch",
        ParentId: null,
        Name: "Ship feature",
        Description: string.Empty,
        DescriptionHtml: string.Empty,
        Status: WorkStatus.InProgress,
        CanEdit: true,
        SubtaskSections: [new SectionView(null, null, [])],
        Assignee: null,
        CanAssign: false,
        Homes: homes,
        Fields: [],
        Tags: [],
        Followers: [],
        IsFollowing: false,
        CanAddToProject: false,
        Dependencies: TaskDependencies.None);

    private void AnswerTask(TaskDetail detail)
    {
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), detail);
        Server.Answer<IOrganisationSettingsService, OrganisationSettings>(service => service.GetAsync(default), new OrganisationSettings());
    }

    private void AnswerDecisions(ProjectDecisions decisions) =>
        Server.Answer<IProjectDecisionsService, ProjectDecisions>(service => service.GetAsync(default!, default), decisions);

    private IRenderedComponent<TaskPane> ShowPane(long projectId) =>
        WaitUntilEditable(Render<TaskPane>(parameters => parameters.Add(component => component.TaskId, 1).Add(component => component.ProjectId, projectId)));

    private IRenderedComponent<ProjectPage> Show(string view = ProjectLink.DECISIONS_VIEW)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo($"{ProjectLink.PathOf(DefaultServerAnswers.LAUNCH)}?{ProjectLink.VIEW_QUERY}={view}");
        return Render<ProjectPage>(parameters => parameters.Add(page => page.ProjectId, DefaultServerAnswers.LAUNCH));
    }
}
