using Bunit;
using Hasana.Application.Reports;
using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Tests;

/// <summary>The reviewer tables of a Report.</summary>
public sealed class ReviewerTableScreenTests : LocalisedContextBase
{
    private static readonly ReportDates DATES = new(new DateOnly(2026, 9, 9), new DateOnly(2026, 12, 8));

    private static readonly ReviewFigures EVERYONE = new() { Asked = 9, Late = 4, TypicalAnswer = TimeSpan.FromHours(4), TypicalDaysLate = 1.5, Waiting = 5, WaitingLate = 3 };

    private static readonly ReviewerTable TABLE = new(
    [
        Row(new Reviewer(ReviewerKind.Person, 1, "Huda"), new ReviewFigures { Asked = 4, Late = 1, TypicalAnswer = TimeSpan.FromHours(5), TypicalDaysLate = 3, Waiting = 2, WaitingLate = 1 }),
        Row(new Reviewer(ReviewerKind.Person, 2, "Sara"), new ReviewFigures { Asked = 1, Waiting = 1 }),
        Row(new Reviewer(ReviewerKind.Person, 3, "Lina"), new ReviewFigures { Asked = 2, Late = 2, TypicalAnswer = TimeSpan.FromDays(1.5), TypicalDaysLate = 2, Waiting = 2, WaitingLate = 2 }),
        Row(new Reviewer(ReviewerKind.Others, null, null), new ReviewFigures { Asked = 40, Late = 30, Waiting = 9, WaitingLate = 9 }),
        Row(new Reviewer(ReviewerKind.UnroutedTeam, 7, "Art"), new ReviewFigures { Asked = 1 }),
        Row(new Reviewer(ReviewerKind.GitHub, null, null), new ReviewFigures { Asked = 1 }),
        Row(new Reviewer(ReviewerKind.FormerMembers, null, null), new ReviewFigures { Asked = 1 }),
    ], EVERYONE);

    [Theory]
    [InlineData("en", "Reviews we give", "Reviews we wait for", new[]
    {
        "Reviewer|Asked|Late|Typical time to answer|Typically late by|Waiting now",
        "Lina|2|2 (100%)|1.5 days|2 working days|2, 2 late",
        "Huda|4|1 (25%)|5 h|3 working days|2, 1 late",
        "Sara|1|0 (0%)|–|–|1",
        "Other reviewers|40|30 (75%)|–|–|9, 9 late",
        "Art, not routed yet|1|0 (0%)|–|–|0",
        "GitHub, pull requests|1|0 (0%)|–|–|0",
        "Former members|1|0 (0%)|–|–|0",
        "Everyone|9|4 (44%)|4 h|1.5 working days|5, 3 late",
    })]
    [InlineData("ar", "مراجعات نقدّمها", "مراجعات ننتظرها", new[]
    {
        "المراجع|طُلبت|متأخرة|الوقت المعتاد للرد|التأخر المعتاد|بالانتظار الآن",
        "Lina|2|2 (100%)|1.5 يوم|يوما عمل|2، المتأخر منها: 2",
        "Huda|4|1 (25%)|5 ساعات|3 أيام عمل|2، المتأخر منها: 1",
        "Sara|1|0 (0%)|–|–|1",
        "مراجعون آخرون|40|30 (75%)|–|–|9، المتأخر منها: 9",
        "Art، لم تُوجَّه بعد|1|0 (0%)|–|–|0",
        "GitHub، طلبات الدمج|1|0 (0%)|–|–|0",
        "أعضاء سابقون|1|0 (0%)|–|–|0",
        "الجميع|9|4 (44%)|4 ساعات|1.5 يوم عمل|5، المتأخر منها: 3",
    })]
    public void A_team_has_two_tables_that_start_with_the_most_late_ones_waiting_and_end_with_everyone(string code, string given, string awaited, string[] rows)
    {
        UseLanguage(code);

        IRenderedComponent<ReportBody> body = Show(TABLE);

        Assert.Equal([given, awaited], body.FindAll("section:has(.reviewer-table) h2").Select(heading => heading.TextContent));
        Assert.Equal(rows, body.FindAll("#report-given tr").Select(row => string.Join('|', row.Children.Select(cell => Plain(cell.TextContent)))));
        Assert.Equal(rows[0].Split('|')[1..], body.FindAll("#report-given tfoot td").Select(cell => cell.GetAttribute("data-title")));
        AssertFitsAPhone(body);
    }

    [Theory]
    [InlineData("Name", "Huda Lina Sara", "Sara Lina Huda")]
    [InlineData("Asked", "Huda Lina Sara", "Sara Lina Huda")]
    [InlineData("Late", "Lina Huda Sara", "Sara Huda Lina")]
    [InlineData("Answer", "Lina Huda Sara", "Huda Lina Sara")]
    [InlineData("LateBy", "Huda Lina Sara", "Lina Huda Sara")]
    public void Every_heading_sorts_and_picked_again_turns_the_order_with_rows_that_are_no_person_still_last(string heading, string first, string again)
    {
        UseLanguage("en");
        IRenderedComponent<ReportBody> body = Show(TABLE);
        Assert.Equal("descending", body.Find("#report-given th:has(#report-given-by-Waiting)").GetAttribute("aria-sort"));

        body.Find($"#report-given-by-{heading}").Click();
        Assert.Equal(first.Split(' '), People(body));
        Assert.Equal(heading == "Name" ? "ascending" : "descending", body.Find("#report-given th[aria-sort]").GetAttribute("aria-sort"));

        body.Find($"#report-given-by-{heading}").Click();
        Assert.Equal(again.Split(' '), People(body));
        Assert.Equal(["Other reviewers", "Art, not routed yet", "GitHub, pull requests", "Former members"], Names(body).Skip(3));
        Assert.Equal(["Lina", "Huda", "Sara"], Names(body, "report-awaited").Take(3));
    }

    [Theory]
    [InlineData("en", "Reviewers", "No review or decision was asked in this period. A longer period may show some.")]
    [InlineData("ar", "المراجعون", "لم تُطلب أي مراجعة أو قرار في هذه الفترة. قد تُظهر فترة أطول بعضها.")]
    public void A_project_has_one_table_which_says_when_nothing_was_asked(string code, string heading, string empty)
    {
        UseLanguage(code);

        IRenderedComponent<ReportBody> body = Render<ReportBody>(parameters => parameters
            .Add(report => report.Report, Report() with { Awaited = new ReviewerTable([], new ReviewFigures()) }));

        Assert.Equal(heading, body.Find("#report-awaited h2").TextContent);
        Assert.Equal(empty, body.Find("#report-awaited-empty").TextContent.Trim());
        Assert.Empty(body.FindAll("#report-given, .reviewer-table"));
    }

    [Theory]
    [InlineData("en", "Asked, sort Reviews we give", "Asked, sort Reviews we wait for", "Asked")]
    [InlineData("ar", "طُلبت، ترتيب مراجعات نقدّمها", "طُلبت، ترتيب مراجعات ننتظرها", "طُلبت")]
    public void A_heading_that_sorts_says_which_table_it_sorts(string code, string given, string awaited, string heading)
    {
        UseLanguage(code);

        IRenderedComponent<ReportBody> body = Show(TABLE);

        Assert.Equal([given, awaited], body.FindAll("[id$=-by-Asked]").Select(button => Plain(button.GetAttribute("aria-label")!)));
        Assert.Equal([heading, heading], body.FindAll("th:has([id$=-by-Asked])").Select(cell => cell.GetAttribute("aria-label")));
        string?[] names = body.FindAll(".reviewer-table button").Select(button => button.GetAttribute("aria-label")).ToArray();
        Assert.Equal(names, names.Distinct());
    }

    private static ReviewerRow Row(Reviewer reviewer, ReviewFigures figures) => new(reviewer, figures);

    private static WorkReport Report() => new(DATES, new CycleFigures(), new CycleFigures(), new ReviewFigures(), new ReviewFigures());

    private static string Plain(string text) => string.Concat(text.Where(letter => letter is not ('\u2068' or '\u2069' or '\u200e' or '\u200f'))).Trim();

    private static IEnumerable<string> Names(IRenderedComponent<ReportBody> body, string id = "report-given") => body.FindAll($"#{id} tbody th").Select(name => Plain(name.TextContent));

    private static IEnumerable<string> People(IRenderedComponent<ReportBody> body) => Names(body).Take(3);

    private IRenderedComponent<ReportBody> Show(ReviewerTable table) =>
        Render<ReportBody>(parameters => parameters.Add(report => report.Report, Report() with { Given = table, Awaited = table }).Add(report => report.Counted, new ReportCondition()));
}
