using Bunit;
using Hasana.Application.Filtering;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Reports;
using Hasana.Application.Search;
using Hasana.Domain.Reports;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>The table of a Report and the lists its numbers open.</summary>
public sealed class ReportNumberScreenTests : LocalisedContextBase
{
    private const long LAUNCH = DefaultServerAnswers.LAUNCH;

    private static readonly ReportDates DATES = new(new DateOnly(2026, 11, 11), new DateOnly(2026, 12, 8));

    private static readonly ReportDates WEEK = new(new DateOnly(2026, 11, 15), new DateOnly(2026, 11, 21));

    private static readonly ReportGroupBy BY_TAG = new(ReportGrouping.Tag);

    private static readonly CycleFigures TASKS = new() { Completed = 12, Typical = TimeSpan.FromDays(3), SlowestTenth = TimeSpan.FromDays(11), ReviewShare = 0.25, TypicalIntakeWait = TimeSpan.FromHours(6), Listed = ReportNumberSet.Of(ReportNumber.Completed, ReportNumber.SlowestTenth, ReportNumber.ReviewWait, ReportNumber.IntakeWait) };

    private static readonly ReviewFigures REVIEWS = new() { Asked = 15, Late = 3, Listed = ReportNumberSet.Of(ReportNumber.Asked, ReportNumber.Late) };

    private static readonly WorkReport REPORT = new(DATES, TASKS, TASKS, REVIEWS, REVIEWS)
    {
        LeftOut = 4,
        Points = [new ReportPoint(WEEK, TASKS, REVIEWS)],
        Breakdown = new ReportBreakdown(BY_TAG,
        [
            new ReportRow(ReportRowKey.Of(5), "Urgent", new CycleFigures { Completed = 2, Typical = TimeSpan.FromDays(2), ReviewShare = 0, Listed = ReportNumberSet.Of(ReportNumber.Completed) }, new ReviewFigures { Asked = 1, Late = 1 }),
            new ReportRow(ReportRowKey.NONE, null, TASKS, REVIEWS),
            new ReportRow(ReportRowKey.PRIVATE, null, new CycleFigures { Completed = 1, Typical = TimeSpan.FromDays(1) }, new ReviewFigures()),
        ], [new ReportGroupBy(ReportGrouping.ReviewType), BY_TAG, new ReportGroupBy(ReportGrouping.Field, "Size")]),
        Awaited = new ReviewerTable(
        [
            new ReviewerRow(new Reviewer(ReviewerKind.Person, 8, "Mona Al-Saud"), REVIEWS),
            new ReviewerRow(new Reviewer(ReviewerKind.Others, null, null), REVIEWS with { Listed = default }),
        ], REVIEWS),
        Given = null,
    };

    private static readonly ReportCondition LATE = new() { Subject = new ReportSubject(ReportSubjectKind.Project, LAUNCH), Dates = DATES, Number = ReportNumber.Late, By = BY_TAG };

    /// <summary>A number of Mona's own Report.</summary>
    private static readonly ReportCondition OWN = new() { PersonId = 8, Dates = DATES, Number = ReportNumber.Late };

    private string Address => Services.GetRequiredService<NavigationManager>().Uri;

    public ReportNumberScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Services.AddSingleton<TimeProvider>(new FakeTimeProvider(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero)));
        Server.Answer<IReportService, WorkReport>(service => service.GetProjectAsync(0, default!, default), REPORT);
        Server.Answer<ISearchService, SearchNames>(service => service.NameAsync(default!, default),
            new SearchNames([new SearchName(FilterValueType.Project, LAUNCH, "Product"), new SearchName(FilterValueType.Tag, 5, "Urgent"), new SearchName(FilterValueType.Person, 8, "Mona Al-Saud")]));
    }

    [Theory]
    [InlineData("en", new[]
    {
        "Tag|Completed tasks|Typical|One in ten over|Waiting for reviews|Typical wait in Intake|Late reviews", "Urgent|2|2 days|–|0%|–|1 (100%)", "No tag|12|3 days|11 days|25%|6 h|3 (20%)",
        "Private|1|1 day|–|–|–|0", "All|12|3 days|11 days|25%|6 h|3 (20%)",
    })]
    [InlineData("ar", new[]
    {
        "الوسم|المهام المكتملة|المعتاد|واحدة من عشر فوق|بانتظار المراجعة|الانتظار المعتاد في طلبات الفريق|مراجعات متأخرة", "Urgent|2|يومان|–|0%|–|1 (100%)", "بلا وسم|12|3 أيام|11 يومًا|25%|6 ساعات|3 (20%)",
        "خاص|1|يوم واحد|–|–|–|0", "الكل|12|3 أيام|11 يومًا|25%|6 ساعات|3 (20%)",
    })]
    public void The_table_has_a_row_for_each_group_and_ends_with_all_and_what_was_left_out_stands_under_it(string code, string[] rows)
    {
        UseLanguage(code);

        IRenderedComponent<ProjectPage> page = ShowReport();

        Assert.Equal(rows, page.FindAll("#report-breakdown tr").Select(row => string.Join('|', row.Children.Select(cell => Plain(cell.TextContent)))));
        Assert.Equal("report-left-out", page.Find("#report-breakdown").NextElementSibling!.Id);
        Assert.All(page.FindAll("#report-breakdown td"), cell => Assert.NotEmpty(cell.GetAttribute("data-title")!));
        Assert.Equal(["--share: 0%", "--share: 25%", "--share: 25%"], page.FindAll("#report-breakdown .report-split-review").Select(part => part.GetAttribute("style")!.TrimEnd(';')));
        AssertFitsAPhone(page);
    }

    [Fact]
    public void Picking_a_grouping_keeps_it_and_the_period_in_the_address_and_asks_for_it()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = ShowReport("&period=4w");
        Assert.Equal(["Review type", "Tag", "Size"], page.FindAll("#report-group option").Select(option => option.TextContent));

        page.Find("#report-group").Change("2");

        Assert.EndsWith("&period=4w&group=field%3ASize", Address);
        page.WaitForAssertion(() => Assert.Equal((ReportPeriod.FourWeeks, new ReportGroupBy(ReportGrouping.Field, "Size")), Asked()));

        (ReportPeriod, ReportGroupBy?) Asked()
        {
            ReportQuery query = Server.Sent<IReportService, ReportQuery>(service => service.GetProjectAsync(0, default!, default), 1)[^1];
            return (query.Period, query.By);
        }
    }

    [Fact]
    public void Each_number_opens_its_own_tasks_over_the_dates_shown_and_those_of_other_reviewers_open_nothing()
    {
        UseLanguage("en");

        IRenderedComponent<ProjectPage> page = ShowReport();

        Assert.Equal(LATE, ConditionOf("#report-late .report-value a"));
        Assert.Equal(LATE with { Number = ReportNumber.SlowestTenth }, ConditionOf("#report-cycle .report-detail a"));
        Assert.Equal(LATE with { Number = ReportNumber.Completed, Row = ReportRowKey.Of(5) }, ConditionOf("#report-breakdown tbody tr td a"));
        Assert.Equal(LATE with { Number = ReportNumber.Completed, Dates = WEEK, Within = DATES }, ConditionOf("#report-cycle-chart .chart-column a"));
        Assert.Equal(LATE with { Number = ReportNumber.Asked, Reviewer = new Reviewer(ReviewerKind.Person, 8, null) }, ConditionOf("#report-awaited tbody tr td a"));
        Assert.Equal("All: Late reviews: 3 (20%)", Plain(page.Find("#report-breakdown tfoot td:last-child a").GetAttribute("aria-label")!));
        Assert.Distinct(page.FindAll("#report-breakdown a").Select(link => link.GetAttribute("aria-label")));
        Assert.Empty(page.FindAll("#report-breakdown tbody tr:first-child td:last-child a"));
        Assert.Empty(page.FindAll("#report-awaited tbody tr:last-child a"));

        ReportCondition? ConditionOf(string selector) => SearchAddress.Read(new Uri(new Uri("https://hasana.test"), page.Find(selector).GetAttribute("href")!).Query).Report;
    }

    [Theory]
    [InlineData("en", "Time to answer", "From the report on Product: Late reviews|11 Nov – 8 Dec, longest first.|Back to the report", "Mona Al-Saud asked 1 Dec answered in 2 days, 1 working day late", "Sara Nasser asked 6 Dec waiting for 3 h",
        "Tasks left out because they are private to others: 2", "Reviews left out because they are by other reviewers: 1")]
    [InlineData("ar", "مدة الإجابة", "من تقرير Product: مراجعات متأخرة|11 نوفمبر – 8 ديسمبر، الأطول أولاً.|العودة إلى التقرير", "Mona Al-Saud طُلبت 1 ديسمبر أُجيبت خلال يومين، متأخرة يوم عمل واحد", "Sara Nasser طُلبت 6 ديسمبر بالانتظار منذ 3 ساعات",
        "مهام مستبعدة لأنها خاصة بآخرين: 2", "مراجعات مستبعدة لأنها لمراجعين آخرين: 1")]
    public void The_list_shows_each_review_counted_and_ends_with_what_it_leaves_out(string code, string column, string note, string answered, string waiting, string hidden, string others)
    {
        UseLanguage(code);
        ReportedReview[] reviews =
        [
            new(new Reviewer(ReviewerKind.Person, 8, "Mona Al-Saud"), new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero), TimeSpan.FromDays(2), 1) { IsAnswered = true },
            new(new Reviewer(ReviewerKind.Person, 9, "Sara Nasser"), new DateTimeOffset(2026, 12, 6, 9, 0, 0, TimeSpan.Zero), TimeSpan.FromHours(3), 0) { IsWaiting = true },
        ];
        AnswerSearch(SearchResults.Empty with
        {
            Tasks = new SearchGroup<TaskResult>([new TaskResult(21, "Set up the rig", WorkStatus.ToDo, 1, "Product") { Reported = ReportedTask.From(reviews) }], 1),
            Remainder = new ReportRemainder(2, 1),
        });

        IRenderedComponent<SearchPage> page = ShowSearch(LATE);

        Assert.Equal([answered, waiting], page.FindAll("#search-task-21 .reported-reviews li").Select(line => Plain(string.Join(' ', line.Children.Select(part => part.TextContent)))));
        Assert.Equal((note, hidden, others), (string.Join('|', page.Find("#search-report").Children.Select(part => Plain(part.TextContent))), page.Find("#search-report-private").TextContent, page.Find("#search-report-others").TextContent));
        Assert.Contains(column, page.FindAll("#search-task .item-table-head span").Select(heading => heading.TextContent));
        Assert.EndsWith($"{ProjectLink.ReportPathOf(LAUNCH)}&period=own&from=2026-11-11&to=2026-12-08&group=tag", page.Find("#search-report-back").GetAttribute("href"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "This report no longer shows this number, or not to you.")]
    [InlineData("ar", "لم يعد هذا التقرير يعرض هذا الرقم، أو لا يعرضه لك.")]
    public void A_number_the_reader_may_not_see_is_refused_in_words(string code, string message)
    {
        UseLanguage(code);
        Server.Refuse<ISearchService, SearchResults>(service => service.SearchAsync(default!, default), Refusal.ReportNumberNotShown);

        Assert.Equal(message, ShowSearch(LATE).Find("[role=alert]").TextContent.Trim());
    }

    [Theory]
    [InlineData("en", "From the report on Product: Late reviews", "From the report on Product: Late reviews, Urgent", "From the report on Product: Late reviews, Mona Al-Saud", "From my report: Late reviews", "From another person’s report: Late reviews")]
    [InlineData("ar", "من تقرير Product: مراجعات متأخرة", "من تقرير Product: مراجعات متأخرة، Urgent", "من تقرير Product: مراجعات متأخرة، Mona Al-Saud", "من تقريري: مراجعات متأخرة", "من تقرير شخص آخر: مراجعات متأخرة")]
    public void One_chip_names_the_report_and_the_number(string code, string whole, string row, string reviewer, string mine, string another)
    {
        UseLanguage(code);

        Assert.Equal(whole, ChipOf(LATE));
        Assert.Equal(row, ChipOf(LATE with { Row = ReportRowKey.Of(5) }));
        Assert.Equal(reviewer, ChipOf(LATE with { Reviewer = new Reviewer(ReviewerKind.Person, 8, null) }));
        Assert.Equal(mine, ChipOf(OWN with { PersonId = DefaultServerAnswers.ADMIN.Id }));
        Assert.Equal(another, ChipOf(OWN));

        string ChipOf(ReportCondition condition)
        {
            IRenderedComponent<SearchBox> box = ShowBox(new SearchQuery(string.Empty, Report: condition));
            box.WaitForAssertion(() => Assert.DoesNotContain(ConditionNaming.NAME_NOT_READ_YET, box.Find("#search-chip-report").TextContent));
            return Plain(box.Find("#search-chip-report").TextContent);
        }
    }

    [Fact]
    public void A_list_from_someone_elses_own_report_has_no_link_to_the_readers()
    {
        UseLanguage("en");
        Server.Refuse<ISearchService, SearchResults>(service => service.SearchAsync(default!, default), Refusal.ReportNumberNotShown);

        Assert.Single(ShowSearch(OWN with { PersonId = DefaultServerAnswers.ADMIN.Id }).FindAll("#search-report-back"));
        IRenderedComponent<SearchPage> page = ShowSearch(OWN);

        Assert.Empty(page.FindAll("#search-report-back"));
        Assert.Equal("From another person’s report: Late reviews", Plain(page.Find("#search-report-number").TextContent));
    }

    [Theory]
    [InlineData("en", 2, 0, "Every task this number counts is private to others.")]
    [InlineData("en", 0, 1, "Every review this number counts is by other reviewers.")]
    [InlineData("en", 2, 1, "Everything this number counts is private to others or by other reviewers.")]
    [InlineData("en", 0, 0, "This number no longer counts any task.")]
    [InlineData("ar", 2, 0, "كل المهام التي يحسبها هذا الرقم خاصة بآخرين.")]
    [InlineData("ar", 0, 1, "كل المراجعات التي يحسبها هذا الرقم لمراجعين آخرين.")]
    [InlineData("ar", 2, 1, "كل ما يحسبه هذا الرقم خاص بآخرين أو لمراجعين آخرين.")]
    [InlineData("ar", 0, 0, "لم يعد هذا الرقم يحسب أي مهمة.")]
    public void A_list_with_nothing_to_show_says_why(string code, int hidden, int others, string message)
    {
        UseLanguage(code);
        AnswerSearch(SearchResults.Empty with { Remainder = new ReportRemainder(hidden, others) });

        Assert.Equal(message, ShowSearch(LATE).Find("#search-empty").TextContent.Trim());
    }

    [Theory]
    [InlineData("en", "Show more")]
    [InlineData("ar", "عرض المزيد")]
    public void A_long_list_shows_more_until_every_task_counted_stands_in_it(string code, string more)
    {
        UseLanguage(code);
        AnswerSearch(PageOf(1, 100));
        IRenderedComponent<SearchPage> page = ShowSearch(LATE);
        Assert.Equal(more, page.Find("#search-task-more").TextContent.Trim());

        AnswerSearch(PageOf(101, 17));
        page.Find("#search-task-more").Click();

        page.WaitForAssertion(() => Assert.Equal(117, page.FindAll("#search-task .list-row").Count));
        Assert.Equal(100, Server.Sent<ISearchService, SearchForm>(service => service.SearchAsync(default!, default))[^1].Offset);
        Assert.Empty(page.FindAll("#search-task-more"));

        SearchResults PageOf(int first, int count) => SearchResults.Empty with
        {
            Tasks = new SearchGroup<TaskResult>(Enumerable.Range(first, count).Select(id => new TaskResult(id, $"Task {id}", WorkStatus.Done, 1, "Product") { Reported = ReportedTask.From(TimeSpan.FromDays(1)) }).ToList(), 117),
        };
    }

    [Fact]
    public void Showing_more_of_a_list_that_changed_meanwhile_skips_no_task_and_keeps_none_that_left()
    {
        List<long> counted = Enumerable.Range(1, 117).Select(id => (long)id).ToList();
        Server.Answer<ISearchService, SearchForm, SearchResults>(service => service.SearchAsync(default!, default), form => SearchResults.Empty with
        {
            Tasks = new SearchGroup<TaskResult>(counted.Skip(form.Offset).Take(SearchForm.MAX_COUNT).Select(id => new TaskResult(id, $"Task {id}", WorkStatus.Done, 1, "Product") { Reported = ReportedTask.From(TimeSpan.FromDays(1)) }).ToList(), counted.Count),
        });
        IRenderedComponent<SearchPage> page = ShowSearch(LATE);
        counted.Remove(5);

        page.Find("#search-task-more").Click();

        page.WaitForAssertion(() => Assert.Equal(counted.Select(id => $"Task {id}"), page.FindAll("#search-task .list-row .row-link").Select(link => link.TextContent.Trim())));
        Assert.Empty(page.FindAll("#search-task-more"));
    }

    [Fact]
    public void The_chip_stays_while_words_are_added_and_can_be_taken_off()
    {
        UseLanguage("en");
        IRenderedComponent<SearchBox> box = ShowBox(new SearchQuery(string.Empty, Report: LATE));

        box.Find("#search-box").Input("rig");
        box.Find("form").Submit();
        Assert.Equal(("rig", LATE), (SearchAddress.Read(new Uri(Address).Query).Text, SearchAddress.Read(new Uri(Address).Query).Report));

        box.Find(".search-chip button").Click();
        Assert.EndsWith("/search?q=rig", Address);
    }

    private static string Plain(string text) =>
        string.Join(' ', new string(text.Where(letter => letter is not ('\u2068' or '\u2069' or '\u200e' or '\u200f' or '\u061c')).ToArray()).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private void AnswerSearch(SearchResults results) => Server.Answer<ISearchService, SearchResults>(service => service.SearchAsync(default!, default), results);

    private IRenderedComponent<ProjectPage> ShowReport(string more = "")
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(ProjectLink.ReportPathOf(LAUNCH) + more);
        return Render<ProjectPage>(parameters => parameters.Add(page => page.ProjectId, LAUNCH));
    }

    private IRenderedComponent<SearchPage> ShowSearch(ReportCondition condition)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(SearchAddress.Write(new SearchQuery(string.Empty, Report: condition)));
        return RenderSignedIn<SearchPage>(DefaultServerAnswers.ADMIN);
    }

    private IRenderedComponent<SearchBox> ShowBox(SearchQuery query)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(SearchAddress.Write(query));
        return RenderSignedIn<SearchBox>(DefaultServerAnswers.ADMIN);
    }
}
