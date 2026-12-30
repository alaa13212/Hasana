using Bunit;
using Hasana.Application.Import;
using Hasana.Domain.Goals;
using Hasana.Domain.Import;
using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Tests;

/// <summary>The Import report on the import page: the load it is of, its entries by project and its pages.</summary>
public sealed class AsanaImportReportScreenTests : LocalisedContextBase
{
    private static readonly DateTimeOffset ENDED = new(2026, 12, 9, 9, 0, 0, TimeSpan.Zero);

    private static readonly ImportReportLoad LATER = new(8, ImportLoadKind.Project, ENDED, "Old site");

    private static readonly ImportReportLoad BULK = new(7, ImportLoadKind.Bulk, ENDED, null);

    private static readonly IReadOnlyList<ImportReportRow> ENTRIES =
    [
        new(1, ImportReportKind.StartDateDropped, "1001", "Spring release", null, new DateOnly(2025, 2, 3)),
        new(2, ImportReportKind.TargetFinishDropped, "1001", "Spring release", null, new DateOnly(2025, 2, 4)),
        new(3, ImportReportKind.CompletionDropped, "1001", "Spring release", null, null),
        new(4, ImportReportKind.OwnerDropped, "1002", "Old site", "Omar Said", null),
        new(5, ImportReportKind.StatusUpdateDropped, "1002", "Old site", "Week 12", null),
        new(6, ImportReportKind.MilestoneMadeTask, "1002", "Old site", "Alpha", null),
        new(7, ImportReportKind.StatusUpdateShortened, "1002", "Old site", "Week 13", null),
        new(8, ImportReportKind.StatusUpdateAuthorDropped, "1002", "Old site", "Huda Salem", null),
        new(9, ImportReportKind.CommentAuthorMissing, "1002", "Old site", "Film", null),
        new(10, ImportReportKind.ProjectDescriptionShortened, "1002", "Old site", null, null),
    ];

    private static readonly ImportLoadView LATEST = new(ImportLoadKind.Bulk, ImportLoadState.Finished, 2, 2, ENDED, ENDED, new ImportAdded(2, 6, 0, 0, 0, 0));

    [Theory]
    [InlineData("en", "Start date dropped|Target finish dropped|Completion dropped", "Not made Project owner|Status update dropped|Milestone became a task|Status update shortened|Status update author shown as Former Asana user|Task with comments shown as by a Former Asana user|Description shortened")]
    [InlineData("ar", "حُذف تاريخ البدء|حُذف موعد الانتهاء المستهدف|حُذف اكتمال المشروع", "لم يُعيَّن مالكًا للمشروع|حُذف تحديث الحالة|أصبح المعلم مهمة|اختُصر تحديث الحالة|يظهر كاتب تحديثات الحالة مستخدمًا سابقًا في Asana|مهمة يظهر كاتب تعليقات فيها مستخدمًا سابقًا في Asana|اختُصر الوصف")]
    public void The_entries_are_listed_project_by_project(string code, string ofSpring, string ofOldSite)
    {
        IRenderedComponent<AsanaImportReport> report = Show(code, new ImportReportView([BULK], BULK, ENTRIES, ENTRIES.Count));

        Assert.Equal(["Spring release", "Old site"], report.FindAll("h3").Select(heading => heading.TextContent.Trim()));
        Assert.Equal(ofSpring.Split('|'), report.FindAll("#import-report-1001 li .text-muted").Select(kind => kind.TextContent));
        Assert.Equal(ofOldSite.Split('|'), report.FindAll("#import-report-1002 li .text-muted").Select(kind => kind.TextContent));
        Assert.Contains("2025", report.Find("#import-report-1001 li").TextContent);
        Assert.Contains("Omar Said", report.Find("#import-report-1002 li").TextContent);
        Assert.Empty(report.FindAll("#import-report-load, #import-report-empty, #show-more-report"));
        AssertFitsAPhone(report);
    }

    [Theory]
    [InlineData("en", "Arrived Private: Asana did not say who may see it")]
    [InlineData("ar", "وصل خاصًا لأن Asana لم توضّح من يمكنه رؤيته")]
    public void A_project_of_unknown_privacy_is_listed_under_its_name(string code, string told)
    {
        ImportReportRow entry = new(1, ImportReportKind.ProjectPrivacyUnknown, "1001", "Spring release", null, null);

        IRenderedComponent<AsanaImportReport> report = Show(code, new ImportReportView([BULK], BULK, [entry], 1));

        Assert.Equal(told, Assert.Single(report.FindAll("#import-report-1001 li")).TextContent.Trim());
        AssertFitsAPhone(report);
    }

    [Theory]
    [InlineData("en", "Had no dates in Asana, so it was given a goal year|Now set by hand: Asana worked it out from its tasks, and it was at|Can no longer edit the goal|Had no team in Asana, so it became an Organisation goal")]
    [InlineData("ar", "بلا تواريخ في Asana، فأُعطي سنة أهداف كاملة|صار يُحدَّد يدويًا بعد أن كانت Asana تحسبه من مهامه، وكان عند|فقد صلاحية تعديل الهدف|بلا فريق في Asana، فأصبح من أهداف المنظمة")]
    public void What_a_goal_lost_is_listed_under_its_name(string code, string kinds)
    {
        IReadOnlyList<ImportReportRow> entries =
        [
            new(1, ImportReportKind.GoalPeriodGiven, "6001", "Paint", null, null),
            new(2, ImportReportKind.GoalMeasuredByTasks, "6001", "Paint", "62%", null),
            new(3, ImportReportKind.GoalEditingLost, "6001", "Paint", "Omar Said", null),
            new(4, ImportReportKind.GoalTeamMissing, "6001", "Paint", null, null),
        ];

        IRenderedComponent<AsanaImportReport> report = Show(code, new ImportReportView([BULK], BULK, entries, entries.Count));

        Assert.Equal("Paint", report.Find("h3").TextContent.Trim());
        Assert.Equal(kinds.Split('|'), report.FindAll("#import-report-6001 li .text-muted").Select(kind => kind.TextContent));
        Assert.Contains("62%", report.FindAll("#import-report-6001 li")[1].TextContent);
        AssertFitsAPhone(report);
    }

    [Theory]
    [InlineData("en", "Left out of the goal Lobby|Left out of the goal, which would sit under itself Grow|Task not connected: a goal takes no tasks Call Lina|Nothing connected: Asana did not show what was|Not counted: the project arrived as a Backlog Ideas|No longer counts all it did in Asana: 62% in Asana, 40% in Hasana|No longer counts all it did in Asana: 62% in Asana, no figure in Hasana|No longer counts all it did in Asana: 1,200.5 SAR in Asana, 900 SAR in Hasana|One connected item left out: Asana did not show it|Not counted: the sub-goal arrived with no measure Win|Sub-goal no longer at its figure in Asana Keep|Closed on the day of the import: Asana did not give its closing day", "Comments and history of Asana goals are not brought in")]
    [InlineData("ar", "لم يُربط بالهدف Lobby|لم يُربط بالهدف لأن الهدف سيقع تحت نفسه Grow|مهمة لم تُربط: لا تُربط المهام بالأهداف Call Lina|لم يُربط به شيء لأن Asana لم تعرض ما كان مرتبطًا به|لا يُحتسب لأن المشروع وصل قائمة أعمال مؤجلة Ideas|لم يعد يحتسب كل ما كان يحتسبه في Asana: 62% في Asana، و40% في Hasana|لم يعد يحتسب كل ما كان يحتسبه في Asana: 62% في Asana، وبلا رقم في Hasana|لم يعد يحتسب كل ما كان يحتسبه في Asana: 1,200.5 SAR في Asana، و900 SAR في Hasana|عنصر مرتبط لم يُستورد لأن Asana لم تعرضه|لا يُحتسب لأن الهدف الفرعي وصل بلا قياس Win|هدف فرعي تغيّر رقمه عما كان في Asana Keep|أُغلق في يوم الاستيراد لأن Asana لم تعطِ يوم إغلاقه", "لا تُستورد التعليقات على الأهداف في Asana ولا سجلها")]
    public void What_a_goal_is_no_longer_connected_to_is_listed_with_its_figures_and_the_comments_left_out_once(string code, string told, string leftOut)
    {
        IReadOnlyList<ImportReportRow> entries =
        [
            new(8, ImportReportKind.GoalCommentsLeftOut, string.Empty, string.Empty, null, null),
            new(1, ImportReportKind.GoalItemDropped, "6001", "Paint", "Lobby", null),
            new(2, ImportReportKind.GoalCircleDropped, "6001", "Paint", "Grow", null),
            new(3, ImportReportKind.GoalTaskDropped, "6001", "Paint", "Call Lina", null),
            new(4, ImportReportKind.GoalItemsUnavailable, "6001", "Paint", null, null),
            new(5, ImportReportKind.GoalBacklogNotCounted, "6001", "Paint", "Ideas", null),
            new(6, ImportReportKind.GoalFigureChanged, "6001", "Paint", "62%", null) { Figure = new GoalAmount(GoalMeasureKind.SubgoalAverage, string.Empty, 40.7m) },
            new(7, ImportReportKind.GoalFigureChanged, "6001", "Paint", "62%", null),
            new(9, ImportReportKind.GoalFigureChanged, "6001", "Paint", null, null) { AsanaFigure = new GoalAmount(GoalMeasureKind.SubgoalSum, "SAR", 1200.5m), Figure = new GoalAmount(GoalMeasureKind.SubgoalSum, "SAR", 900) },
            new(10, ImportReportKind.GoalItemWithheld, "6001", "Paint", null, null),
            new(11, ImportReportKind.GoalSubgoalUnmeasured, "6001", "Paint", "Win", null),
            new(12, ImportReportKind.GoalSubgoalChanged, "6001", "Paint", "Keep", null),
            new(13, ImportReportKind.GoalClosingDayMissing, "6001", "Paint", null, null),
        ];

        IRenderedComponent<AsanaImportReport> report = Show(code, new ImportReportView([BULK], BULK, entries, entries.Count));

        Assert.Equal(told.Split('|'), PartsOf(report, "#import-report-6001 li"));
        Assert.Contains(leftOut, report.Markup);
        AssertFitsAPhone(report);
    }

    [Theory]
    [InlineData("en", "File or link left off the task: Asana did not give it or Hasana did not download it lost.png Task: Film|Approval became an ordinary task; in Asana it was approved Launch|Tasks may be old: Asana did not share the task list again, so an earlier crawl's was used|Comments left out: Asana did not share them Cut Task: Film|Duration left off the task: it is negative or over 100,000 hours Effort Task: Film|Duration left off: it is negative or over 100,000 hours Effort Task template: Poster")]
    [InlineData("ar", "ملف أو رابط لم يُرفق بالمهمة لأن Asana لم تعطه أو لم ينزّله Hasana lost.png المهمة: Film|أصبحت الموافقة مهمة عادية، وكانت مقبولة في Asana Launch|قد تكون المهام قديمة لأن Asana لم تعرض قائمتها مجددًا، فاستُخدمت قائمة جلب سابق|لم تُستورد التعليقات لأن Asana لم تعرضها Cut المهمة: Film|مدة لم تُضف إلى المهمة لأنها سالبة أو تتجاوز 100,000 ساعة Effort المهمة: Film|مدة حُذفت لأنها سالبة أو تتجاوز 100,000 ساعة Effort قالب المهمة: Poster")]
    public void What_a_task_lost_links_to_the_task(string code, string told)
    {
        IReadOnlyList<ImportReportRow> entries =
        [
            new(1, ImportReportKind.TaskFileDropped, "1001", "Spring release", "lost.png", null) { Task = new ImportReportTask("Film", "/projects/4?task=7") },
            new(2, ImportReportKind.ApprovalApprovedMadeTask, "1001", "Spring release", "Launch", null) { Task = new ImportReportTask("Launch", "/projects/4?task=8") },
            new(3, ImportReportKind.TasksOutdated, "1001", "Spring release", null, null),
            new(4, ImportReportKind.CommentsUnavailable, "1001", "Spring release", "Cut", null) { Task = new ImportReportTask("Film", null) },
            new(5, ImportReportKind.TaskDurationDropped, "1001", "Spring release", "Effort", null) { Task = new ImportReportTask("Film", null) },
            new(6, ImportReportKind.TaskTemplateDurationDropped, "1001", "Spring release", "Effort", null) { Template = "Poster" },
        ];

        IRenderedComponent<AsanaImportReport> report = Show(code, new ImportReportView([BULK], BULK, entries, entries.Count));

        Assert.Equal(told.Split('|'), PartsOf(report, "#import-report-1001 li"));
        Assert.Equal([("Film", "/projects/4?task=7"), ("Launch", "/projects/4?task=8")], report.FindAll("#import-report-1001 a").Select(link => (link.TextContent, link.GetAttribute("href")!)));
        AssertFitsAPhone(report);
    }

    [Theory]
    [InlineData("en", "Archived portfolio left out|Left out of the portfolio|Can no longer edit the portfolio|Team not added to the portfolio")]
    [InlineData("ar", "محفظة مؤرشفة لم تُستورد|لم يُضف إلى المحفظة|فقد صلاحية تعديل المحفظة|فريق لم يُضف إلى المحفظة")]
    public void What_a_portfolio_lost_is_listed_under_its_name(string code, string kinds)
    {
        IReadOnlyList<ImportReportRow> entries =
        [
            new(1, ImportReportKind.PortfolioArchived, "4001", "Launches", null, null),
            new(2, ImportReportKind.PortfolioItemDropped, "4001", "Launches", "Lobby", null),
            new(3, ImportReportKind.PortfolioEditingLost, "4001", "Launches", "Omar Said", null),
            new(4, ImportReportKind.PortfolioTeamDropped, "4001", "Launches", "Sales", null),
        ];

        IRenderedComponent<AsanaImportReport> report = Show(code, new ImportReportView([BULK], BULK, entries, entries.Count));

        Assert.Equal("Launches", report.Find("h3").TextContent.Trim());
        Assert.Equal(kinds.Split('|'), report.FindAll("#import-report-4001 li .text-muted").Select(kind => kind.TextContent));
        Assert.Contains("Omar Said", report.FindAll("#import-report-4001 li")[2].TextContent);
        AssertFitsAPhone(report);
    }

    [Theory]
    [InlineData("en", "Start date of a task dropped|Dependency dropped, this import did not bring in both tasks|Dependency dropped, a task would wait on itself|Dependency dropped, a task already has 30 dependencies|Dependency dropped, one of its tasks was deleted")]
    [InlineData("ar", "حُذف تاريخ بدء مهمة|حُذف اعتماد لم يجلب هذا الاستيراد مهمتيه كلتيهما|حُذف اعتماد يجعل مهمة تنتظر نفسها|حُذف اعتماد لأن لإحدى مهمتيه 30 اعتمادية بالفعل|حُذف اعتماد لأن إحدى مهمتيه محذوفة")]
    public void A_dropped_dependency_names_the_task_that_waits_and_the_one_it_waits_on(string code, string kinds)
    {
        ImportReportRow[] dropped =
        [
            new(1, ImportReportKind.TaskStartDateDropped, "1001", "Spring release", "Film", new DateOnly(2025, 2, 3)),
            new(2, ImportReportKind.DependencyEndMissing, "1001", "Spring release", "Write copy", null, "Build the hero"),
            new(3, ImportReportKind.DependencyCircleDropped, "1001", "Spring release", "Write copy", null, "Print"),
            new(4, ImportReportKind.DependencyPastLimitDropped, "1001", "Spring release", "Write copy", null, "Proofread"),
            new(5, ImportReportKind.DependencyEndDeleted, "1001", "Spring release", "Write copy", null, "Film"),
        ];

        IRenderedComponent<AsanaImportReport> report = Show(code, new ImportReportView([BULK], BULK, dropped, dropped.Length));

        string waitsOn = code == "ar" ? "تنتظر" : "waits on";
        Assert.Equal(kinds.Split('|'), report.FindAll("li .text-muted:first-child").Select(kind => kind.TextContent));
        Assert.DoesNotContain(waitsOn, report.FindAll("li")[0].TextContent);
        Assert.Matches($@"Write copy\s+{waitsOn} Build the hero", report.FindAll("li")[1].TextContent);
        AssertFitsAPhone(report);
    }

    [Theory]
    [InlineData("en", "Assigns nobody: Asana does not tell the assignee Task template: Poster|Not made a Follower: no active person here Omar Said Task template: Poster")]
    [InlineData("ar", "لا يُسند إلى أحد لأن Asana لا تذكر المكلف قالب المهمة: Poster|لم يُضف متابعًا لأنه ليس شخصًا نشطًا هنا Omar Said قالب المهمة: Poster")]
    public void What_a_Task_template_lost_is_listed_with_the_name_of_the_template(string code, string told)
    {
        ImportReportRow[] lost =
        [
            new(1, ImportReportKind.TaskTemplateAssignsNobody, "1001", "Spring release", null, null) { Template = "Poster" },
            new(2, ImportReportKind.TaskTemplateFollowerDropped, "1001", "Spring release", "Omar Said", null) { Template = "Poster" },
        ];

        IRenderedComponent<AsanaImportReport> report = Show(code, new ImportReportView([BULK], BULK, lost, lost.Length));

        Assert.Equal(told.Split('|'), PartsOf(report, "#import-report-1001 li"));
        AssertFitsAPhone(report);
    }

    [Theory]
    [InlineData("en", "Project template not brought in Team: Art Roles: Designer, Writer Newest project made from it: Old site", "Project template not brought in No imported project was made from it", "Forms and rules are not brought in: Asana lets no program read them")]
    [InlineData("ar", "قالب مشروع لم يُستورد الفريق: Art الأدوار: Designer، Writer أحدث مشروع أُنشئ منه: Old site", "قالب مشروع لم يُستورد لم يُنشأ منه أي مشروع مستورد", "لا تُستورد النماذج والقواعد لأن Asana لا تتيح لأي برنامج قراءتها")]
    public void A_project_template_is_listed_with_its_team_roles_and_newest_project_and_forms_and_rules_once(string code, string campaign, string fair, string whole)
    {
        ImportReportRow[] entries =
        [
            new(3, ImportReportKind.FormsAndRulesLeftOut, string.Empty, string.Empty, null, null),
            new(1, ImportReportKind.ProjectTemplateLeftOut, "9001", "Campaign", null, null) { ProjectTemplate = new ImportReportProjectTemplate("Art", ["Designer", "Writer"], 12, "Old site") },
            new(2, ImportReportKind.ProjectTemplateLeftOut, "9002", "Fair", null, null) { ProjectTemplate = new ImportReportProjectTemplate(null, [], null, null) },
        ];

        IRenderedComponent<AsanaImportReport> report = Show(code, new ImportReportView([BULK], BULK, entries, entries.Length));

        Assert.Equal(["Campaign", "Fair"], report.FindAll("h3").Select(heading => heading.TextContent.Trim()));
        Assert.Equal([campaign], PartsOf(report, "#import-report-9001 li"));
        Assert.Equal([fair], PartsOf(report, "#import-report-9002 li"));
        Assert.Equal([whole], PartsOf(report, "#import-report-whole-load li"));
        Assert.EndsWith("/projects/12", report.Find("#import-report-9001 li a").GetAttribute("href"));
        AssertFitsAPhone(report);
    }

    [Theory]
    [InlineData("en", "Comments on Asana status updates are not brought in")]
    [InlineData("ar", "لا تُستورد التعليقات على تحديثات الحالة في Asana")]
    public void What_the_whole_load_left_out_is_listed_above_the_projects_under_no_name(string code, string told)
    {
        ImportReportRow whole = new(9, ImportReportKind.StatusUpdateCommentsLeftOut, string.Empty, string.Empty, null, null);

        IRenderedComponent<AsanaImportReport> report = Show(code, new ImportReportView([BULK], BULK, [whole, ENTRIES[0]], 2));

        Assert.Equal(told, Assert.Single(report.FindAll("#import-report-whole-load li")).TextContent.Trim());
        Assert.Equal(["Spring release"], report.FindAll("h3").Select(heading => heading.TextContent.Trim()));
        Assert.Empty(report.FindAll("#import-report-empty"));
        AssertFitsAPhone(report);
    }

    [Theory]
    [InlineData("en", "Later import, ", "Bulk import, ")]
    [InlineData("ar", "استيراد لاحق، ", "استيراد كامل، ")]
    public void A_person_picks_the_load_whose_report_they_read(string code, string later, string bulk)
    {
        IRenderedComponent<AsanaImportReport> report = Show(code, new ImportReportView([LATER, BULK], LATER, ENTRIES, ENTRIES.Count));
        string[] loads = report.FindAll("#import-report-load option").Select(option => option.TextContent).ToArray();
        Assert.StartsWith(later, loads[0]);
        Assert.EndsWith(": Old site", loads[0]);
        Assert.StartsWith(bulk, loads[1]);

        report.Find("#import-report-load").Change("1");

        Assert.Equal((7L, null), (Asked()[^1].LoadId, Asked()[^1].AfterId));
        AssertFitsAPhone(report);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void More_entries_are_read_after_the_last_one_shown_and_added_to_the_list_until_all_are_shown(string code)
    {
        IRenderedComponent<AsanaImportReport> report = Show(code, new ImportReportView([BULK], BULK, ENTRIES.Take(4).ToList(), ENTRIES.Count));
        Answer(new ImportReportView([BULK], BULK, ENTRIES.Skip(4).ToList(), ENTRIES.Count));

        report.Find("#show-more-report").Click();

        report.WaitForAssertion(() => Assert.Empty(report.FindAll("#show-more-report")));
        Assert.Equal(4L, Asked()[^1].AfterId);
        Assert.Equal(["Spring release", "Old site"], report.FindAll("h3").Select(heading => heading.TextContent.Trim()));
        Assert.Equal((3, 7), (report.FindAll("#import-report-1001 li").Count, report.FindAll("#import-report-1002 li").Count));
        AssertFitsAPhone(report);
    }

    [Fact]
    public void The_report_is_read_again_only_when_another_load_has_ended()
    {
        IRenderedComponent<AsanaImportReport> report = Show("en", new ImportReportView([BULK], BULK, ENTRIES, ENTRIES.Count));
        report.Render(parameters => parameters.Add(component => component.LatestLoad, LATEST with { Added = new ImportAdded(2, 6, 0, 0, 0, 0) }));
        Assert.Single(Asked());
        Answer(new ImportReportView([LATER, BULK], LATER, ENTRIES.Skip(3).ToList(), 3));

        report.Render(parameters => parameters.Add(component => component.LatestLoad, LATEST with { EndedAt = ENDED.AddDays(1) }));

        report.WaitForAssertion(() => Assert.Equal(["Old site"], report.FindAll("h3").Select(heading => heading.TextContent.Trim())));
        Assert.Equal(2, Asked().Count);
    }

    [Fact]
    public async Task Entries_already_shown_stay_when_a_later_load_ends_while_an_earlier_report_is_read()
    {
        IRenderedComponent<AsanaImportReport> report = Show("en", new ImportReportView([LATER, BULK], LATER, ENTRIES, ENTRIES.Count));
        Answer(new ImportReportView([LATER, BULK], BULK, ENTRIES.Take(4).ToList(), ENTRIES.Count));
        report.Find("#import-report-load").Change("1");
        Answer(new ImportReportView([LATER, BULK], BULK, ENTRIES.Skip(4).ToList(), ENTRIES.Count));
        await report.WaitForElement("#show-more-report").ClickAsync();
        report.WaitForAssertion(() => Assert.Equal(ENTRIES.Count, report.FindAll("li").Count));

        report.Render(parameters => parameters.Add(component => component.LatestLoad, LATEST with { EndedAt = ENDED.AddDays(1) }));

        report.WaitForAssertion(() => Assert.Equal(4, Asked().Count));
        Assert.Equal(ENTRIES.Count, report.FindAll("li").Count);
    }

    [Theory]
    [InlineData("en", "This import dropped and changed nothing.")]
    [InlineData("ar", "لم يحذف هذا الاستيراد شيئًا ولم يغيّر شيئًا.")]
    public void A_load_that_lost_nothing_says_so_and_no_load_shows_no_report(string code, string words)
    {
        IRenderedComponent<AsanaImportReport> report = Show(code, new ImportReportView([BULK], BULK, [], 0));
        Assert.Equal(words, report.Find("#import-report-empty").TextContent);

        Answer(ImportReportView.NONE);
        report.Render(parameters => parameters.Add(component => component.LatestLoad, null));

        report.WaitForAssertion(() => Assert.Empty(report.FindAll("#import-report")));
    }

    /// <summary>The words of each entry <paramref name="selector" /> finds, without the marks around names.</summary>
    private static IEnumerable<string> PartsOf(IRenderedComponent<AsanaImportReport> report, string selector) => report.FindAll(selector)
        .Select(entry => string.Join(' ', entry.QuerySelectorAll(".list-col-grow > span").Select(part => Flat(part.TextContent.Replace("\u2068", "").Replace("\u2069", "")).Trim())));

    private IReadOnlyList<ImportReportQuery> Asked() => Server.Sent<IImportLoadService, ImportReportQuery>(service => service.GetReportAsync(default!, default));

    private void Answer(ImportReportView view) => Server.Answer<IImportLoadService, ImportReportView>(service => service.GetReportAsync(default!, default), view);

    private IRenderedComponent<AsanaImportReport> Show(string code, ImportReportView view)
    {
        UseLanguage(code);
        Answer(view);
        IRenderedComponent<AsanaImportReport> report = Render<AsanaImportReport>(parameters => parameters.Add(component => component.LatestLoad, LATEST));
        report.WaitForAssertion(() => Assert.NotNull(report.Find("#import-report")));
        return report;
    }
}
