using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Activity;
using Hasana.Application.Filtering;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Portfolios;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Domain.Projects;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Hasana.Domain.Visibility;
using Hasana.Server.Client.Tests.Extensions;

namespace Hasana.Server.Client.Tests;

public sealed class ProjectOverviewTests : LocalisedContextBase
{
    private static readonly PersonSummary MONA = new(8, "Mona Al-Saud", "mona@alnoor.example");

    private readonly StubChangeFeed _feed = new();
    private readonly StubBrowserTextArea _textArea = new();

    public ProjectOverviewTests()
    {
        Services.AddSingleton<IBrowserTextArea>(_textArea);
        Services.AddSingleton<IChangeFeed>(_feed);
        Services.AddSingleton<TimeProvider>(new Microsoft.Extensions.Time.Testing.FakeTimeProvider(DefaultServerAnswers.POSTED));
    }

    [Theory]
    [InlineData("en", "Overview", "Description", "Project activity", "Tasks", "Waiting in Intake", "In review", "Awaiting decision", "Nothing has changed in this project yet.")]
    [InlineData("ar", "نظرة عامة", "الوصف", "نشاط المشروع", "المهام", "بانتظار الفرز في طلبات الفريق", "قيد المراجعة", "بانتظار القرار", "لم يتغير شيء في هذا المشروع بعد.")]
    public void The_Overview_tab_shows_the_description_the_counts_and_the_activity_in_the_interface_language(
        string code, string tab, string description, string activity, string tasks, string intake, string review, string decision, string empty)
    {
        UseLanguage(code);

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Equal(tab, page.Find("#view-overview").TextContent);
        Assert.Equal("true", page.Find("#view-overview").GetAttribute("aria-selected"));
        Assert.Equal([description, code == "en" ? "Status updates" : "تحديثات الحالة", code == "en" ? "Finished work" : "العمل المنجز", activity, code == "en" ? "Project roles" : "أدوار المشروع", code == "en" ? "Key resources" : "الموارد الأساسية"], page.FindAll("#project-overview h2.section-title").Select(heading => heading.TextContent.Trim()));
        Assert.Equal(tasks, page.Find("#overview-counts-card").GetAttribute("aria-label"));
        Assert.Equal(empty, page.Find("#project-activity-section p").TextContent);
        Assert.Equal([code == "en" ? "Late" : "متأخرة", intake, review, decision], page.FindAll("#overview-counts-card a span:first-child").Select(label => label.TextContent));
        Assert.Equal(["4", "2", "3", "1"], page.FindAll("#overview-counts-card a span:last-child").Select(count => count.TextContent));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "4 of 10 tasks completed", "At risk")]
    [InlineData("ar", "اكتمل 4 من 10 من المهام", "معرّض للخطر")]
    public void The_Overview_heads_with_the_row_a_portfolio_shows_under_the_dates_and_lists_the_portfolios_that_list_the_project(string code, string progress, string status)
    {
        UseLanguage(code);
        Server.Answer<IProjectOverviewService, ProjectOverview>(service => service.GetOverviewAsync(0, default),
            DefaultServerAnswers.LAUNCH_OVERVIEW with { Headline = DefaultServerAnswers.LAUNCH_HEADLINE with { Status = new ProjectStatusReadout(StatusUpdateValue.AtRisk, IsLate: true) }, Portfolios = [DefaultServerAnswers.PORTFOLIOS[1]] });

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Contains(progress, page.Find("#overview-headline .headline-progress").TextContent, StringComparison.Ordinal);
        Assert.Equal(status, page.Find("#overview-headline .status-badge").TextContent);
        Assert.Equal(code == "en" ? "Status late" : "تحديث الحالة متأخر", page.Find("#overview-headline .status-late").TextContent);
        page.Find(".page-head #project-dates-toggle").Click();
        Assert.Single(page.FindAll("#project-dates"));
        Assert.NotNull(page.Find(".page-head #project-dates #project-target-finish"));
        Assert.Empty(page.FindAll("#overview-headline .headline-finish"));
        Assert.Equal(PortfolioLink.PathOf(DefaultServerAnswers.PORTFOLIOS[1].Id), page.Find("#overview-portfolios a").GetAttribute("href"));
        Assert.Equal("Hiring", page.Find("#overview-portfolios a bdi").TextContent);
        AssertFitsAPhone(page);
    }

    [Fact]
    public void Overview_comes_first_among_the_tabs_and_the_List_is_not_selected_on_it()
    {
        IRenderedComponent<ProjectPage> page = Show();

        Assert.Equal(["view-overview", "view-list", "view-board", "view-calendar", "view-timeline", "view-decisions", "view-report"], page.FindAll("#view-tabs a").Select(tab => tab.Id));
        Assert.Equal("false", page.Find("#view-list").GetAttribute("aria-selected"));
        Assert.Empty(page.FindAll("#task-list, #filter-menu"));
    }

    [Fact]
    public void Each_count_links_to_the_List_with_the_filter_that_lists_those_tasks()
    {
        IRenderedComponent<ProjectPage> page = Show();

        Assert.Equal(new[] { OverviewCounts.LateFilter(), OverviewCounts.IntakeFilter(), OverviewCounts.ReviewFilter(), OverviewCounts.DecisionFilter() }.Select(filter => FilterAddress.Write(filter)),
            new[] { "#overview-count-late", "#overview-count-intake", "#overview-count-review", "#overview-count-decision" }.Select(id => FilterOf(page.Find(id).GetAttribute("href")!)));
        Assert.All(page.FindAll("#overview-counts-card a"), link => Assert.StartsWith($"/projects/{DefaultServerAnswers.LAUNCH}?filter=", link.GetAttribute("href")));
    }

    [Fact]
    public async Task A_reader_who_may_not_change_the_description_reads_it_and_one_who_may_edits_and_saves_it()
    {
        IRenderedComponent<ProjectPage> editing = Show();
        editing.Find("#edit-project-description").Click();
        editing.Find("#project-description").Input("Ship **launch** soon");
        await editing.LeaveTextAsync(_textArea, "project-description");
        ProjectDescriptionForm sent = Assert.Single(Server.Sent<IProjectOverviewService, ProjectDescriptionForm>(service => service.DescribeProjectAsync(default!, default)));

        Assert.Equal((DefaultServerAnswers.LAUNCH, "Ship **launch** soon", true), (sent.ProjectId, sent.Description, sent.IsLeaving));

        Server.Answer<IProjectOverviewService, ProjectOverview>(service => service.GetOverviewAsync(0, default),
            DefaultServerAnswers.LAUNCH_OVERVIEW with { CanEdit = false, Description = string.Empty });
        IRenderedComponent<ProjectPage> reading = Show();

        Assert.Empty(reading.FindAll("#edit-project-description, textarea"));
        Assert.Contains("launch", reading.Find("#project-description-text").InnerHtml);
    }

    [Theory]
    [InlineData("en", "Mona Al-Saud changed how dependents shift from Consume buffer: only overlapping tasks move to None: they keep their dates")]
    [InlineData("ar", "Mona Al-Saud غيّر طريقة إزاحة المهام التابعة من استهلاك الهامش: تتحرك المهام المتداخلة فقط إلى بلا إزاحة: تبقى تواريخها")]
    public void A_Shift_mode_change_reads_as_a_sentence(string code, string sentence)
    {
        UseLanguage(code);
        Server.Answer<IProjectOverviewService, ProjectOverview>(service => service.GetOverviewAsync(0, default), DefaultServerAnswers.LAUNCH_OVERVIEW with
        {
            Activity =
            [
                new ProjectActivityView(MONA.AsActor(), DefaultServerAnswers.POSTED.AddMinutes(-5), ProjectActivityKind.ShiftModeChanged, null, null)
                {
                    FromShiftMode = ShiftMode.ConsumeBuffer,
                    ToShiftMode = ShiftMode.None,
                },
            ],
        });

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Equal(sentence, page.Find("#project-activity .activity-text").TextContent);
    }

    [Theory]
    [InlineData("en", "changed the description", "changed who can read this project from Public to the workspace to Private", "changed the review rules")]
    [InlineData("ar", "غيّر الوصف", "غيّر من يقرأ هذا المشروع من عام لمساحة العمل إلى خاص", "غيّر قواعد المراجعة")]
    public void Each_kind_of_entry_reads_as_a_sentence_with_who_and_a_relative_time_with_the_exact_time_on_hover(string code, string described, string visibility, string rules)
    {
        UseLanguage(code);
        Server.Answer<IProjectOverviewService, ProjectOverview>(service => service.GetOverviewAsync(0, default), DefaultServerAnswers.LAUNCH_OVERVIEW with
        {
            Activity =
            [
                new ProjectActivityView(MONA.AsActor(), DefaultServerAnswers.POSTED.AddMinutes(-5), ProjectActivityKind.ReviewRulesChanged, null, null),
                new ProjectActivityView(MONA.AsActor(), DefaultServerAnswers.POSTED.AddHours(-2), ProjectActivityKind.VisibilityChanged, ItemVisibility.Public, ItemVisibility.Private),
                new ProjectActivityView(new PersonSummary(9, "Huda Nasser[bot]", "h@alnoor.example").AsActor(), DefaultServerAnswers.POSTED.AddDays(-1), ProjectActivityKind.DescriptionChanged, null, null),
            ],
        });

        IRenderedComponent<ProjectPage> page = Show();

        IReadOnlyList<IElement> entries = page.FindAll("#project-activity .activity-text");
        Assert.EndsWith(rules, entries[0].TextContent);
        Assert.EndsWith(visibility, entries[1].TextContent);
        Assert.Equal(code == "en" ? "Huda Nasser[bot] changed the description" : "Huda Nasser[bot] غيّر الوصف", entries[2].TextContent);
        Assert.StartsWith("Mona Al-Saud", entries[0].TextContent);
        Assert.All(page.FindAll("#project-activity time"), time => Assert.False(string.IsNullOrEmpty(time.GetAttribute("title"))));
        Assert.Contains(described, entries[2].TextContent);
    }

    [Theory]
    [InlineData("en", "made Huda Nasser the Project owner", "changed the Project owner from Huda Nasser to Mona Al-Saud", "removed Huda Nasser as Project owner")]
    [InlineData("ar", "عيّن Huda Nasser مالكًا للمشروع", "غيّر مالك المشروع من Huda Nasser إلى Mona Al-Saud", "أزال Huda Nasser من ملكية المشروع")]
    public void An_owner_change_reads_as_who_was_named_replaced_or_removed(string code, string named, string changed, string removed)
    {
        UseLanguage(code);
        PersonSummary huda = new(9, "Huda Nasser", "h@alnoor.example");
        Server.Answer<IProjectOverviewService, ProjectOverview>(service => service.GetOverviewAsync(0, default), DefaultServerAnswers.LAUNCH_OVERVIEW with
        {
            Activity =
            [
                OwnerEntry(null, huda),
                OwnerEntry(huda, MONA),
                OwnerEntry(huda, null),
            ],
        });

        IRenderedComponent<ProjectPage> page = Show();

        page.WaitForAssertion(() =>
        {
            foreach (string sentence in new[] { named, changed, removed })
                Assert.Contains(sentence, page.Find("#project-activity").TextContent);
        });
    }

    [Theory]
    [InlineData("en", "posted the status update “Week one”", "deleted the status update “Week one”")]
    [InlineData("ar", "نشر تحديث الحالة «Week one»", "حذف تحديث الحالة «Week one»")]
    public void Posting_and_deleting_a_Status_update_read_as_sentences(string code, string posted, string deleted)
    {
        UseLanguage(code);
        ProjectActivityView entry = new(MONA.AsActor(), DefaultServerAnswers.POSTED, ProjectActivityKind.StatusUpdatePosted, null, null) { ToLabelOrName = "Week one" };
        Server.Answer<IProjectOverviewService, ProjectOverview>(service => service.GetOverviewAsync(0, default), DefaultServerAnswers.LAUNCH_OVERVIEW with
        {
            Activity = [entry, entry with { Kind = ProjectActivityKind.StatusUpdateDeleted, ToLabelOrName = null, FromLabelOrName = "Week one" }],
        });

        IRenderedComponent<ProjectPage> page = Show();

        page.WaitForAssertion(() =>
        {
            foreach (string sentence in new[] { posted, deleted })
                Assert.Contains(sentence, page.Find("#project-activity").TextContent);
        });
    }

    [Theory]
    [InlineData("en", "changed the status cadence from Every 2 weeks to Monthly")]
    [InlineData("ar", "غيّر وتيرة تحديث الحالة من كل أسبوعين إلى شهريًا")]
    public void A_Status_cadence_change_reads_as_a_sentence(string code, string sentence)
    {
        UseLanguage(code);
        Server.Answer<IProjectOverviewService, ProjectOverview>(service => service.GetOverviewAsync(0, default), DefaultServerAnswers.LAUNCH_OVERVIEW with
        {
            Activity = [new ProjectActivityView(MONA.AsActor(), DefaultServerAnswers.POSTED, ProjectActivityKind.StatusCadenceChanged, null, null) { FromCadence = StatusCadence.EveryTwoWeeks, ToCadence = StatusCadence.Monthly }],
        });

        IRenderedComponent<ProjectPage> page = Show();

        page.WaitForAssertion(() => Assert.Contains(sentence, page.Find("#project-activity").TextContent));
    }

    [Theory]
    [InlineData("en", "gave Huda Nasser the Project role “Design”", "changed the Project role of Huda Nasser from “Design” to “Delivery”", "removed the Project role “Delivery” of Huda Nasser", "added the Key resource brief.pdf", "took off the Key resource brief.pdf", "restored the Key resource brief.pdf")]
    [InlineData("ar", "منح Huda Nasser دور «Design» في المشروع", "غيّر دور Huda Nasser في المشروع من «Design» إلى «Delivery»", "أزال دور «Delivery» في المشروع عن Huda Nasser", "أضاف المورد الأساسي brief.pdf", "أزال المورد الأساسي brief.pdf", "استعاد المورد الأساسي brief.pdf")]
    public void Role_and_Key_resource_changes_read_as_sentences(string code, string given, string changed, string taken, string added, string removed, string restored)
    {
        UseLanguage(code);
        PersonSummary huda = new(9, "Huda Nasser", "h@alnoor.example");
        ProjectActivityView role = new(MONA.AsActor(), DefaultServerAnswers.POSTED, ProjectActivityKind.RoleChanged, null, null) { RolePerson = huda };
        ProjectActivityView resource = new(MONA.AsActor(), DefaultServerAnswers.POSTED, ProjectActivityKind.KeyResourceAdded, null, null);
        Server.Answer<IProjectOverviewService, ProjectOverview>(service => service.GetOverviewAsync(0, default), DefaultServerAnswers.LAUNCH_OVERVIEW with
        {
            Activity =
            [
                role with { ToLabelOrName = "Design" },
                role with { FromLabelOrName = "Design", ToLabelOrName = "Delivery" },
                role with { FromLabelOrName = "Delivery" },
                resource with { ToLabelOrName = "brief.pdf" },
                resource with { Kind = ProjectActivityKind.KeyResourceRemoved, FromLabelOrName = "brief.pdf" },
                resource with { Kind = ProjectActivityKind.KeyResourceRestored, ToLabelOrName = "brief.pdf" },
            ],
        });

        IRenderedComponent<ProjectPage> page = Show();

        page.WaitForAssertion(() =>
        {
            foreach (string sentence in new[] { given, changed, taken, added, removed, restored })
                Assert.Contains(sentence, page.Find("#project-activity").TextContent);
        });
    }

    [Theory]
    [InlineData("en", "Project owner", "No owner")]
    [InlineData("ar", "مالك المشروع", "بلا مالك")]
    public void Whoever_may_work_on_the_project_names_its_owner_or_none_in_place(string code, string heading, string none)
    {
        UseLanguage(code);
        PersonSummary huda = new(9, "Huda Nasser", "h@alnoor.example");
        Server.Answer<IProjectOverviewService, ProjectOverview>(service => service.GetOverviewAsync(0, default), DefaultServerAnswers.LAUNCH_OVERVIEW with { Owner = MONA });
        Server.Answer<IProjectService, IReadOnlyList<PersonSummary>>(service => service.GetOwnerCandidatesAsync(0, default), new[] { huda, MONA });
        IRenderedComponent<ProjectPage> page = Show();

        Assert.Contains(heading, page.FindAll(".overview-strip .fact-name").Select(name => name.TextContent));
        Assert.Equal(MONA.Name, page.Find("#project-owner").TextContent.Trim());
        Assert.Empty(Server.CallsTo<IProjectService>(service => service.GetOwnerCandidatesAsync(0, default)));
        page.Find("#project-owner").Click();
        Assert.Equal([none, huda.Name, MONA.Name], page.FindAll("#project-owner-options button").Select(option => option.TextContent.Trim()));
        page.Find("#project-owner-option-1").Click();
        page.Find("#project-owner").Click();
        page.Find("#project-owner-option-0").Click();

        Assert.Equal([(DefaultServerAnswers.LAUNCH, (long?)huda.Id), (DefaultServerAnswers.LAUNCH, null)],
            Server.Sent<IProjectService, ProjectOwnerForm>(service => service.SetOwnerAsync(default!, default)).Select(form => (form.ProjectId, form.PersonId)));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "No owner")]
    [InlineData("ar", "بلا مالك")]
    public void A_reader_sees_the_owner_or_that_there_is_none_and_changes_nothing(string code, string none)
    {
        UseLanguage(code);
        Server.Answer<IProjectOverviewService, ProjectOverview>(service => service.GetOverviewAsync(0, default),
            DefaultServerAnswers.LAUNCH_OVERVIEW with { CanEdit = false, Owner = MONA });

        IRenderedComponent<ProjectPage> owned = Show();

        Assert.Equal(MONA.Name, owned.Find("#project-owner").TextContent.Trim());
        Assert.Empty(owned.FindAll("#project-owner-card button"));

        Server.Answer<IProjectOverviewService, ProjectOverview>(service => service.GetOverviewAsync(0, default), DefaultServerAnswers.LAUNCH_OVERVIEW with { CanEdit = false });

        Assert.Equal(none, Show().Find("#project-owner").TextContent.Trim());
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public void A_refused_owner_says_why(string code)
    {
        UseLanguage(code);
        Server.Answer<IProjectService, IReadOnlyList<PersonSummary>>(service => service.GetOwnerCandidatesAsync(0, default), new[] { MONA });
        Server.Refuse<IProjectService>(service => service.SetOwnerAsync(default!, default), Refusal.ProjectOwnerNotInTeam);
        IRenderedComponent<ProjectPage> page = Show();

        page.Find("#project-owner").Click();
        page.Find("#project-owner-option-1").Click();

        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("[role=alert]")));
    }

    [Theory]
    [InlineData("en", "Show earlier changes")]
    [InlineData("ar", "عرض التغييرات الأقدم")]
    public void Showing_earlier_changes_reads_the_activity_page_by_page_and_Show_the_latest_only_goes_back(string code, string earlier)
    {
        UseLanguage(code);
        AnswerActivity(45);
        IRenderedComponent<ProjectPage> page = Show();

        Assert.Equal(10, page.FindAll("#project-activity li").Count);
        Assert.Equal(earlier, page.Find("#project-activity-earlier").TextContent.Trim());
        ShowEarlier(page, 20);
        ShowEarlier(page, 40);
        ShowEarlier(page, 45);
        Assert.Empty(page.FindAll("#project-activity-earlier"));
        Assert.Equal([null, 26L, 6L], ActivityReads().Select(query => query.Before?.EntryId));

        page.Find("#project-activity-latest").Click();

        Assert.Equal(10, page.FindAll("#project-activity li").Count);
        Assert.Single(page.FindAll("#project-activity-earlier"));
        Assert.Empty(page.FindAll("#project-activity-latest"));
    }

    [Fact]
    public async Task A_change_made_meanwhile_reads_the_pages_shown_again()
    {
        AnswerActivity(45);
        IRenderedComponent<ProjectPage> page = Show();
        ShowEarlier(page, 20);
        ShowEarlier(page, 40);
        AnswerActivity(46);

        await page.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Project, DefaultServerAnswers.LAUNCH)));

        page.WaitForAssertion(() => Assert.True(ActivityReads().Count > 2));
        Assert.All(ActivityReads().Skip(2), query => Assert.Equal((null, DefaultServerAnswers.POSTED.AddMinutes(-39)), (query.Before, query.BackTo)));
        Assert.Equal(40, page.FindAll("#project-activity li").Count);
    }

    [Fact]
    public void Earlier_changes_that_are_refused_leave_the_latest_on_the_screen_with_the_reason()
    {
        AnswerActivity(45);
        Server.Refuse<IProjectOverviewService, ActivityPage<ProjectActivityView>>(service => service.GetActivityAsync(default!, default), Refusal.UnknownProject);
        IRenderedComponent<ProjectPage> page = Show();

        page.Find("#project-activity-earlier").Click();

        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#project-activity-section [role=alert]")));
        Assert.Equal(10, page.FindAll("#project-activity li").Count);
    }

    [Fact]
    public async Task A_page_refused_at_first_is_read_once_when_a_change_reads_the_pages_again()
    {
        AnswerActivity(45);
        Server.Refuse<IProjectOverviewService, ActivityPage<ProjectActivityView>>(service => service.GetActivityAsync(default!, default), Refusal.UnknownProject);
        IRenderedComponent<ProjectPage> page = Show();
        page.Find("#project-activity-earlier").Click();
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll("#project-activity-section [role=alert]")));
        AnswerActivity(45);
        ShowEarlier(page, 20);
        int reads = ActivityReads().Count();

        await page.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Project, DefaultServerAnswers.LAUNCH)));

        page.WaitForAssertion(() => Assert.True(ActivityReads().Count() > reads));
        Assert.All(ActivityReads(), query => Assert.Null(query.Before));
        Assert.Equal(20, page.FindAll("#project-activity li").Count);
    }

    [Fact]
    public void A_project_with_no_more_to_show_offers_no_earlier_changes()
    {
        Assert.Empty(Show().FindAll("#project-activity-earlier"));
    }

    [Fact]
    public void A_description_change_entry_opens_its_changes()
    {
        Server.Answer<IProjectOverviewService, ProjectOverview>(service => service.GetOverviewAsync(0, default), DefaultServerAnswers.LAUNCH_OVERVIEW with
        {
            Activity = [new ProjectActivityView(MONA.AsActor(), DefaultServerAnswers.POSTED, ProjectActivityKind.DescriptionChanged, null, null, 77)],
        });
        Server.Answer<IProjectOverviewService, DescriptionDiff>(service => service.GetDescriptionChangesAsync(0, 0, default), new DescriptionDiff([new DiffLine(DiffKind.Added, [new DiffPart(DiffKind.Added, "Brand new")])]));
        IRenderedComponent<ProjectPage> page = Show();

        page.Find("#description-changes-77").Click();

        page.WaitForAssertion(() => Assert.Equal("Brand new", page.Find("#description-changes-77-dialog-diff ins").TextContent));
    }

    [Fact]
    public void Project_members_show_for_a_Private_project_and_the_counts_follow_them_in_the_phone_order()
    {
        Server.Answer<IProjectOverviewService, ProjectOverview>(service => service.GetOverviewAsync(0, default),
            DefaultServerAnswers.LAUNCH_OVERVIEW with { Members = [new ProjectMemberSummary(8, "Mona Al-Saud")] });

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Equal(["Mona Al-Saud"], page.FindAll("#overview-members .list-col-grow").Select(member => member.TextContent));
        Assert.Equal(["project-description-section", "project-status-updates", "project-roles-card", "project-key-resources-card", "project-members-card", "activity-grid", "project-activity-section"],
            page.FindAll("#project-overview section").OrderBy(section => PhoneOrderOf(section)).Select(section => section.Id));
        Assert.All(new[] { ".overview-main > section", ".overview-side > section" }.Select(page.FindAll),
            column => Assert.Equal(column.OrderBy(PhoneOrderOf).Select(section => section.Id), column.Select(section => section.Id)));
    }

    [Theory]
    [InlineData("en", "Open tasks", "Oldest open task", "Completed", "23 days", "12 in the last 14 days")]
    [InlineData("ar", "المهام المفتوحة", "أقدم مهمة مفتوحة", "المكتملة", "23 يومًا", "12 خلال آخر 14 يومًا")]
    public void A_Backlog_is_headed_by_its_health_instead_of_Status_updates_with_the_oldest_task_linked(
        string code, string open, string oldest, string completed, string age, string count)
    {
        UseLanguage(code);
        ShowBacklog(new BacklogHealth(7, new OldestOpenTask(23, 31, "Fix the roof"), 12, 14));

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Empty(page.FindAll("#project-status-updates, #project-dates"));
        Assert.Equal([open, oldest, completed], page.FindAll("#overview-headline .text-muted").Select(label => label.TextContent));
        Assert.Equal("7", page.Find("#overview-headline .headline-open .headline-value").TextContent);
        Assert.Equal([age, "Fix the roof"], page.FindAll("#overview-headline .headline-oldest a > span").Select(part => part.TextContent.Trim()));
        Assert.Equal(ProjectLink.OverviewTaskPathOf(DefaultServerAnswers.LAUNCH, 31), page.Find("#overview-headline .headline-oldest a").GetAttribute("href"));
        Assert.Equal(count, page.Find("#overview-headline .headline-throughput .headline-value").TextContent);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "23 days", "No open tasks")]
    [InlineData("ar", "23 يومًا", "لا توجد مهام مفتوحة")]
    public void An_oldest_task_the_reader_may_not_read_shows_its_age_alone_and_no_open_task_says_so(string code, string age, string none)
    {
        UseLanguage(code);
        ShowBacklog(new BacklogHealth(1, new OldestOpenTask(23, null, null), 0, 14));

        IRenderedComponent<ProjectPage> hidden = Show();

        Assert.Equal(age, hidden.Find("#overview-headline .headline-oldest .headline-value").TextContent);
        Assert.Empty(hidden.FindAll("#overview-headline a"));

        ShowBacklog(new BacklogHealth(0, null, 0, 14));

        Assert.Equal(none, Show().Find("#overview-headline .headline-oldest .headline-value").TextContent);
    }

    [Theory]
    [InlineData("en", 0, "0 days", "3 in the last 30 days")]
    [InlineData("en", 1, "1 day", "3 in the last 1 day")]
    [InlineData("ar", 0, "اليوم", "3 خلال آخر 30 يومًا")]
    [InlineData("ar", 1, "يوم واحد", "3 خلال آخر يوم")]
    [InlineData("ar", 2, "يومان", "3 خلال آخر يومين")]
    [InlineData("ar", 3, "3 أيام", "3 خلال آخر 3 أيام")]
    [InlineData("ar", 100, "100 يوم", "3 خلال آخر 100 يوم")]
    public void The_oldest_age_and_the_completion_window_read_correctly_for_any_number_of_days(string code, int days, string age, string count)
    {
        UseLanguage(code);
        ShowBacklog(new BacklogHealth(1, new OldestOpenTask(days, null, null), 3, days == 0 ? 30 : days));

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Equal(age, page.Find("#overview-headline .headline-oldest .headline-value").TextContent);
        Assert.Equal(count, page.Find("#overview-headline .headline-throughput .headline-value").TextContent);
    }

    [Fact]
    public void A_public_project_shows_no_members_card()
    {
        Assert.Empty(Show().FindAll("#project-members-card"));
    }

    [Fact]
    public void Only_counts_that_need_someone_show()
    {
        Server.Answer<IProjectOverviewService, ProjectOverview>(service => service.GetOverviewAsync(0, default), DefaultServerAnswers.LAUNCH_OVERVIEW with { Counts = new OverviewCounts(0, 3, 0, 0) });
        Assert.Equal(["overview-count-review"], Show().FindAll("#overview-counts-card a").Select(count => count.Id));

        Server.Answer<IProjectOverviewService, ProjectOverview>(service => service.GetOverviewAsync(0, default), DefaultServerAnswers.LAUNCH_OVERVIEW with { Counts = new OverviewCounts(0, 0, 0, 0) });
        Assert.Empty(Show().FindAll("#overview-counts-card"));
    }

    [Theory]
    [InlineData("en", "Assigned to you")]
    [InlineData("ar", "المُسندة إليك")]
    public void The_readers_own_open_tasks_are_counted_first_and_lead_to_them(string code, string text)
    {
        UseLanguage(code);
        Server.Answer<IProjectOverviewService, ProjectOverview>(service => service.GetOverviewAsync(0, default), DefaultServerAnswers.LAUNCH_OVERVIEW with { Counts = new OverviewCounts(0, 3, 0, 0, 5) });

        IElement mine = Show().FindAll("#overview-counts-card a")[0];

        Assert.Equal((text, "5"), (mine.QuerySelector(".fact-name")!.TextContent, mine.QuerySelector(".fact-value")!.TextContent));
        Assert.Equal(FilterAddress.Write(ReadyFilters.MyOpen()), FilterOf(mine.GetAttribute("href")!));
    }

    private static int PhoneOrderOf(IElement section) => int.Parse(section.ClassList.Single(name => name.StartsWith("order-", StringComparison.Ordinal) && char.IsDigit(name[^1]))[6..]);

    private static string FilterOf(string href) => Uri.UnescapeDataString(href[(href.IndexOf("filter=", StringComparison.Ordinal) + "filter=".Length)..]);

    private static ProjectActivityView Entry(int index) =>
        new(MONA.AsActor(), DefaultServerAnswers.POSTED.AddMinutes(-index), ProjectActivityKind.ReviewRulesChanged, null, null);

    private static void ShowEarlier(IRenderedComponent<ProjectPage> page, int shown)
    {
        page.Find("#project-activity-earlier").Click();
        page.WaitForAssertion(() => Assert.Equal(shown, page.FindAll("#project-activity li").Count));
    }

    private IReadOnlyList<ActivityQuery> ActivityReads() => Server.Sent<IProjectOverviewService, ActivityQuery>(service => service.GetActivityAsync(default!, default));

    /// <summary>Answers with an activity of <paramref name="count" /> entries, the newest with the highest id, in pages of twenty.</summary>
    private void AnswerActivity(int count)
    {
        ProjectActivityView[] all = Enumerable.Range(0, count).Select(index => Entry(index) with { Id = count - index }).ToArray();
        Server.Answer<IProjectOverviewService, ProjectOverview>(service => service.GetOverviewAsync(0, default), DefaultServerAnswers.LAUNCH_OVERVIEW with { Activity = all.Take(10).ToArray(), HasMoreActivity = true });
        Server.Answer<IProjectOverviewService, ActivityQuery, ActivityPage<ProjectActivityView>>(service => service.GetActivityAsync(default!, default), query =>
        {
            ProjectActivityView[] earlier = all.Where(entry => query.Before is null || entry.Id < query.Before.EntryId).ToArray();
            int size = Math.Max(earlier.Count(entry => entry.At >= query.BackTo), 20);
            return new ActivityPage<ProjectActivityView>(earlier.Take(size).ToArray(), earlier.Length > size);
        });
    }

    private static ProjectActivityView OwnerEntry(PersonSummary? from, PersonSummary? to) =>
        new(MONA.AsActor(), DefaultServerAnswers.POSTED, ProjectActivityKind.OwnerChanged, null, null, FromOwner: from, ToOwner: to);

    private void ShowBacklog(BacklogHealth health)
    {
        DefaultServerAnswers.AnswerProject(Server, DefaultServerAnswers.LAUNCH_DETAIL with { Kind = ProjectKind.Backlog });
        Server.Answer<IProjectOverviewService, ProjectOverview>(service => service.GetOverviewAsync(0, default), DefaultServerAnswers.LAUNCH_OVERVIEW with { Headline = DefaultServerAnswers.IDEAS_HEADLINE with { Backlog = health } });
    }

    private IRenderedComponent<ProjectPage> Show()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(ProjectLink.OverviewPathOf(DefaultServerAnswers.LAUNCH));
        return Render<ProjectPage>(parameters => parameters.Add(project => project.ProjectId, DefaultServerAnswers.LAUNCH));
    }
}
