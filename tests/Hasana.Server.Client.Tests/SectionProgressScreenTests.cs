using System.Globalization;
using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Filtering;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class SectionProgressScreenTests : ProjectPageContextBase
{
    private const long SKETCH = 41;
    private const long POLISH = 42;
    private const long LATER = 43;

    private static readonly SectionProgress SKETCHING = new(SKETCH, "رسم", 9, 6, 1, 1, 1, 0, null);
    private static readonly SectionProgress POLISHED = new(POLISH, "Polish", 5, 5, 0, 0, 0, 0, null);
    private static readonly SectionProgress EMPTY = new(LATER, "Later", 0, 0, 0, 0, 0, 0, null);
    private static readonly SectionProgress OPEN_IDEAS = new(SKETCH, "رسم", 8, 3, 0, 0, 0, 2, 14);

    private static readonly FilterGroup BY_NAME = new() { Conditions = [new FilterCondition { Field = FilterField.Name, Operator = FilterOperator.Contains, Values = ["hero"] }] };

    private static readonly ProjectDetail DETAIL = DefaultServerAnswers.LAUNCH_DETAIL with
    {
        Sections =
        [
            new SectionView(null, null, [Dated(20, "Loose")]),
            new SectionView(SKETCH, "رسم", [Dated(21, "Sketch the hero")]),
            new SectionView(POLISH, "Polish", [Dated(22, "Review shots")]),
            new SectionView(LATER, "Later", []),
        ],
        Progress = [SKETCHING, POLISHED, EMPTY],
    };

    private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    public SectionProgressScreenTests()
    {
        DefaultServerAnswers.AnswerProject(Server, DETAIL);
    }

    [Theory]
    [InlineData("en", "", "6 of 9", "All 5 done", "6 of 9 tasks completed. Open: 3, late: 1, in review: 1, awaiting decision: 1")]
    [InlineData("ar", "", "6 من 9", "اكتملت كلها، 5", "اكتمل 6 من 9 من المهام. مفتوحة: 3، متأخرة: 1، قيد المراجعة: 1، بانتظار القرار: 1")]
    [InlineData("en", "board", "6 of 9", "All 5 done", "6 of 9 tasks completed. Open: 3, late: 1, in review: 1, awaiting decision: 1")]
    [InlineData("ar", "board", "6 من 9", "اكتملت كلها، 5", "اكتمل 6 من 9 من المهام. مفتوحة: 3، متأخرة: 1، قيد المراجعة: 1، بانتظار القرار: 1")]
    public void Named_sections_of_the_List_and_the_Board_show_how_far_they_are_and_tell_the_split(string code, string view, string figure, string finished, string split)
    {
        UseLanguage(code);
        Navigation.NavigateTo(view.Length == 0 ? ProjectLink.PathOf(DefaultServerAnswers.LAUNCH) : ProjectLink.BoardPathOf(DefaultServerAnswers.LAUNCH));

        IRenderedComponent<ProjectPage> page = Show();

        IReadOnlyList<IElement> marks = page.FindAll(".section-heading .section-progress");
        Assert.Equal([figure, finished], marks.Select(FigureOf));
        Assert.Equal(("6", "9"), (marks[0].QuerySelector("progress")!.GetAttribute("value"), marks[0].QuerySelector("progress")!.GetAttribute("max")));
        Assert.Equal((split, split), (marks[0].GetAttribute("title"), marks[0].QuerySelector(".sr-only")!.TextContent));
        Assert.Null(marks[1].QuerySelector("progress"));
        Assert.NotNull(marks[1].QuerySelector(".section-finished svg"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "6 of 9", "ltr")]
    [InlineData("ar", "6 من 9", "rtl")]
    public void The_Timeline_marks_its_sections_in_the_direction_of_the_language(string code, string figure, string direction)
    {
        UseLanguage(code);
        Navigation.NavigateTo(ProjectLink.TimelinePathOf(DefaultServerAnswers.LAUNCH));

        IRenderedComponent<ProjectPage> page = Show();

        IElement mark = page.FindAll(".timeline-canvas .section-progress")[0];
        Assert.Equal(figure, FigureOf(mark));
        Assert.Equal(direction, mark.Closest(".timeline-section-line")!.GetAttribute("dir"));
        Assert.Equal(2, page.FindAll(".timeline-canvas .section-progress").Count);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "2 open, 3 done in 14 days")]
    [InlineData("ar", "2 مفتوحة، 3 مكتملة في 14 يومًا")]
    public void A_section_of_a_Backlog_counts_within_the_completion_window_and_has_no_bar(string code, string figure)
    {
        UseLanguage(code);
        Answer(DETAIL with { Kind = ProjectKind.Backlog, Progress = [OPEN_IDEAS] });

        IElement mark = Assert.Single(Show().FindAll(".section-progress"));

        Assert.Equal(figure, FigureOf(mark));
        Assert.Null(mark.QuerySelector("progress, svg"));
    }

    [Theory]
    [InlineData("en", "6 of 9 · 1 shown")]
    [InlineData("ar", "6 من 9 · المعروض 1")]
    public void A_filter_adds_how_many_tasks_show(string code, string figure)
    {
        UseLanguage(code);
        FilterByName();

        Assert.Equal(figure, FigureOf(Show().FindAll(".section-progress")[0]));
    }

    [Fact]
    public void A_folded_section_is_kept_for_the_reader_whatever_they_may_edit()
    {
        Answer(DETAIL with { CanEdit = false });
        IRenderedComponent<ProjectPage> page = Show();

        Fold(page, SKETCH);

        Assert.True(IsHidden(page, SKETCH));
        FoldSectionForm sent = Assert.Single(Folds());
        Assert.Equal((DefaultServerAnswers.LAUNCH, SKETCH, true), (sent.ProjectId, sent.SectionId, sent.IsFolded));
    }

    [Fact]
    public void A_refused_fold_opens_the_section_again()
    {
        Server.Refuse<IProjectService>(service => service.FoldSectionAsync(default!, default), Refusal.UnknownSection);
        IRenderedComponent<ProjectPage> page = Show();

        Fold(page, SKETCH);

        Assert.False(IsHidden(page, SKETCH));
    }

    [Fact]
    public void A_folded_section_opens_by_itself_while_a_filter_finds_something_in_it()
    {
        Answer(DETAIL with { FoldedSectionIds = [SKETCH, LATER] });
        Assert.True(IsHidden(Show(), SKETCH));
        FilterByName();

        IRenderedComponent<ProjectPage> page = Show();

        Assert.False(IsHidden(page, SKETCH));
        Assert.Empty(page.FindAll($"#tasks-{LATER}"));
        Fold(page, SKETCH);
        Assert.True(IsHidden(page, SKETCH));
        Assert.Empty(Folds());
    }

    [Fact]
    public void Tasks_in_no_section_and_columns_of_the_Board_do_not_fold()
    {
        Assert.Empty(Show().FindAll("section:has(#tasks-none) .section-heading .expand-button"));
        Navigation.NavigateTo(ProjectLink.BoardPathOf(DefaultServerAnswers.LAUNCH));

        Assert.Empty(Show().FindAll(".board-column .section-heading .expand-button"));
    }

    [Theory]
    [InlineData("en", "Sections", "6 of 9", "5 of 5", "No tasks", "Completed", "In review", "Awaiting decision", "Late", "Other open")]
    [InlineData("ar", "الأقسام", "6 من 9", "5 من 5", "لا مهام", "مكتملة", "قيد المراجعة", "بانتظار القرار", "متأخرة", "مفتوحة أخرى")]
    public void The_Overview_lists_the_sections_with_their_parts_in_the_projects_order(string code, string heading, string first, string second, string none, params string[] parts)
    {
        UseLanguage(code);

        IRenderedComponent<ProjectPage> page = ShowOverview([SKETCHING, POLISHED, EMPTY]);

        Assert.Equal(heading, page.Find("#project-sections-card h2").TextContent.Trim());
        Assert.Equal(parts, page.FindAll("#overview-sections-legend .report-key").Select(key => key.TextContent));
        Assert.Equal(["رسم", "Polish", "Later"], page.FindAll("#overview-sections .section-line-name").Select(name => name.TextContent));
        Assert.Equal([first, second, none], page.FindAll("#overview-sections .section-line-total").Select(total => total.TextContent));
        Assert.Equal(["6", "1", "1", "1"], page.FindAll($"#overview-section-{SKETCH} .section-part").Select(part => part.TextContent));
        Assert.Equal(["--share: 100%", "--share: 55%", "--share: 0%"], page.FindAll("#overview-sections .section-parts").Select(bar => bar.GetAttribute("style")));
        Assert.Contains(parts[0], page.Find($"#overview-section-{SKETCH} .section-part").GetAttribute("aria-label"), StringComparison.Ordinal);
        AssertFitsAPhone(page);
    }

    [Fact]
    public void A_part_opens_the_List_with_its_filter_and_completed_tasks_shown()
    {
        IRenderedComponent<ProjectPage> page = ShowOverview([SKETCHING]);
        string late = page.Find($"#overview-section-{SKETCH} .section-part.is-late").GetAttribute("href")!;
        string whole = page.Find($"#overview-section-{SKETCH} .section-line-name").GetAttribute("href")!;

        Navigation.NavigateTo(late);
        Show();
        ProjectQuery ofPart = LastQuery();
        Navigation.NavigateTo(whole);
        Show();

        Assert.Equal([FilterField.Section, FilterField.Late], ofPart.Where!.Conditions.Select(condition => condition.Field));
        Assert.Equal(TaskFilter.All, ofPart.Filter);
        Assert.Equal(SKETCH.ToString(CultureInfo.InvariantCulture), Assert.Single(Assert.Single(LastQuery().Where!.Conditions).Values));
    }

    [Theory]
    [InlineData("en", "2 open", "Completed in 14 days")]
    [InlineData("ar", "2 مفتوحة", "مكتملة في 14 يومًا")]
    public void A_Backlogs_completed_part_covers_the_completion_window(string code, string total, string completed)
    {
        UseLanguage(code);

        IRenderedComponent<ProjectPage> page = ShowOverview([OPEN_IDEAS]);

        Assert.Equal(total, page.Find(".section-line-total").TextContent);
        Assert.Equal(completed, page.Find("#overview-sections-legend .is-completed").TextContent);
        Assert.Contains("show=", page.Find(".section-part.is-completed").GetAttribute("href"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_project_without_named_sections_has_no_widget() => Assert.Empty(ShowOverview([]).FindAll("#project-sections-card"));

    private static TaskRow Dated(long id, string name) => new(id, name, WorkStatus.ToDo, 0, DueDate: new DateOnly(2026, 12, 10));

    private static string FigureOf(IElement mark) => mark.QuerySelector("span[aria-hidden]")!.TextContent;

    private static bool IsHidden(IRenderedComponent<ProjectPage> page, long sectionId) => page.Find($"div:has(> #tasks-{sectionId})").HasAttribute("hidden");

    private static void Fold(IRenderedComponent<ProjectPage> page, long sectionId) => page.Find($"section[data-drag-id='{sectionId}'] .section-heading .expand-button").Click();

    private void Answer(ProjectDetail detail) => DefaultServerAnswers.AnswerProject(Server, detail);

    private void FilterByName() => Navigation.NavigateTo(ProjectLink.PathOf(DefaultServerAnswers.LAUNCH).WithFilter(FilterAddress.Write(BY_NAME)));

    private IReadOnlyList<FoldSectionForm> Folds() => Server.Sent<IProjectService, FoldSectionForm>(service => service.FoldSectionAsync(default!, default));

    private ProjectQuery LastQuery() => Server.Sent<IProjectService, ProjectQuery>(service => service.GetProjectAsync(default!, default))[^1];

    private IRenderedComponent<ProjectPage> ShowOverview(IReadOnlyList<SectionProgress> sections)
    {
        Server.Answer<IProjectOverviewService, ProjectOverview>(service => service.GetOverviewAsync(0, default), DefaultServerAnswers.LAUNCH_OVERVIEW with { Sections = sections });
        Navigation.NavigateTo(ProjectLink.OverviewPathOf(DefaultServerAnswers.LAUNCH));
        return Show();
    }
}
