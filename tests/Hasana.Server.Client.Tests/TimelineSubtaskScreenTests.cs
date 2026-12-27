using AngleSharp.Dom;
using Bunit;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class TimelineSubtaskScreenTests : ProjectPageContextBase
{
    private const long HERO = 20;
    private const long INK = 21;
    private const long SHADE = 22;
    private const long BETA = 23;

    private static readonly DateOnly DUE = new(2026, 12, 10);
    private static readonly TaskRow INK_ROW = new(INK, "Ink the hero", WorkStatus.ToDo, 0, MONA, DueDate: DUE);
    private static readonly SectionView WORK = new(null, null, [new TaskRow(HERO, "Sketch the hero", WorkStatus.InProgress, 3, MONA, DueDate: DUE), new TaskRow(BETA, "Beta", WorkStatus.ToDo, 0, DueDate: DUE, IsMilestone: true)]);

    private static readonly ProjectDetail FOLDED = DefaultServerAnswers.LAUNCH_DETAIL with { Sections = [WORK], Parents = [new ParentTask(HERO, 2, false, [])] };

    private static readonly ProjectDetail EXPANDED = FOLDED with
    {
        Parents = [new ParentTask(HERO, 2, true, [INK_ROW, new TaskRow(SHADE, "Shade the hero", WorkStatus.ToDo, 0)])],
        Dependencies = new ProjectDependencies { Lines = [new DependencyLine(INK, BETA, DependencyType.FinishToStart, IsInConflict: false)] },
        DateRights = [new TaskDateRights(INK, true, true, "Art")],
    };

    private readonly StubChangeFeed _feed = new();

    private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    public TimelineSubtaskScreenTests()
    {
        Services.AddSingleton<IChangeFeed>(_feed);
        Server.Answer<IProjectService>(service => service.ExpandSubtasksAsync(default!, default));
    }

    [Theory]
    [InlineData("en", "2 · Subtasks of \u2068Sketch the hero\u2069", "Subtask of Sketch the hero")]
    [InlineData("ar", "2 · المهام الفرعية لـ \u2068Sketch the hero\u2069", "مهمة فرعية من Sketch the hero")]
    public async Task The_count_of_a_task_with_subtasks_expands_them_under_it_for_everyone(string code, string words, string parent)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = ShowWith(FOLDED);
        Assert.Equal(["timeline-task-20", "timeline-task-23"], Bars(page));
        Assert.Equal(("2", "false", words), CountOf(page));
        Assert.Single(page.FindAll(".timeline-canvas .timeline-fold"));

        DefaultServerAnswers.AnswerProject(Server, EXPANDED);
        await page.Find("#timeline-fold-20").ClickAsync();

        ExpandSubtasksForm form = Assert.Single(Expanded());
        Assert.Equal((DefaultServerAnswers.LAUNCH, HERO, true), (form.ProjectId, form.TaskId, form.IsExpanded));
        Assert.Equal(["timeline-task-20", "timeline-task-21", "timeline-task-23"], Bars(page));
        Assert.Equal(("2", "true", words), CountOf(page));
        Assert.Contains("is-subtask", page.Find("#timeline-task-21").ParentElement!.ClassList);
        Assert.Contains(parent, page.Find("#timeline-task-21").TextContent);
        Assert.Contains(parent, page.Find("#timeline-grid-task-21").TextContent);
        Assert.Contains("--top: 72px", page.Find("#timeline-task-21").ParentElement!.GetAttribute("style"));

        await page.Find("#timeline-grid-fold-20").ClickAsync();
        Assert.False(Expanded()[^1].IsExpanded);
    }

    [Fact]
    public void An_expanded_subtask_has_its_lines_and_drags_like_any_other_task()
    {
        UseLanguage("en");

        IRenderedComponent<ProjectPage> page = ShowWith(EXPANDED);

        Assert.Single(page.FindAll("#timeline-link-21-23"));
        Assert.False(page.Find("#timeline-task-21").HasAttribute("data-timeline-fixed"));
    }

    [Theory]
    [InlineData("en", "Subtask of Sketch the hero")]
    [InlineData("ar", "مهمة فرعية من Sketch the hero")]
    public void An_expanded_subtask_with_no_date_is_unscheduled_and_the_agenda_lists_the_same_ones(string code, string parent)
    {
        UseLanguage(code);

        IRenderedComponent<ProjectPage> page = ShowWith(EXPANDED);

        Assert.Contains(parent, page.Find("#timeline-unscheduled-task-22 .agenda-parent").TextContent);
        Assert.Contains(parent, page.Find("#agenda-unscheduled-task-22 .agenda-parent").TextContent);
        Assert.Contains(parent, page.Find("#agenda-week-2026-12-06-task-21 .agenda-parent").TextContent);
        Assert.Empty(page.FindAll("#timeline-agenda .timeline-fold"));
    }

    [Theory]
    [InlineData("en", "2 · Subtasks of \u2068Sketch the hero\u2069", "Subtask of Sketch the hero")]
    [InlineData("ar", "2 · المهام الفرعية لـ \u2068Sketch the hero\u2069", "مهمة فرعية من Sketch the hero")]
    public async Task A_task_with_no_date_expands_from_the_panel_and_its_dated_subtasks_stand_in_its_place_on_the_chart_naming_it(string code, string words, string parent)
    {
        UseLanguage(code);
        SectionView undated = WORK with { Tasks = [WORK.Tasks[0] with { DueDate = null }, WORK.Tasks[1]] };
        IRenderedComponent<ProjectPage> page = ShowWith(FOLDED with { Sections = [undated] });
        Assert.Equal(["timeline-task-23"], Bars(page));
        Assert.Equal(("2", "false", words), CountOf(page, "#timeline-unscheduled-fold-20"));

        DefaultServerAnswers.AnswerProject(Server, EXPANDED with { Sections = [undated] });
        await page.Find("#timeline-unscheduled-fold-20").ClickAsync();

        Assert.True(Assert.Single(Expanded()).IsExpanded);
        Assert.Empty(page.FindAll("#task-pane-heading"));
        Assert.Equal(("2", "true", words), CountOf(page, "#timeline-unscheduled-fold-20"));
        Assert.Equal(["timeline-task-21", "timeline-task-23"], Bars(page));
        Assert.DoesNotContain("is-subtask", page.Find("#timeline-task-21").ParentElement!.ClassList);
        Assert.Equal(parent, page.Find("#timeline-task-21 .timeline-parent").TextContent.Trim());
        Assert.Equal(parent, page.Find("#timeline-grid-task-21 .timeline-parent").TextContent.Trim());
        Assert.Equal(["20", "22"], page.FindAll("[data-timeline-unscheduled]").Select(item => item.GetAttribute("data-timeline-unscheduled")));
        Assert.Contains(parent, page.Find("#agenda-week-2026-12-06-task-21 .agenda-parent").TextContent);
        Assert.Single(page.FindAll("#agenda-unscheduled-task-20"));
    }

    [Fact]
    public async Task Someone_who_does_not_work_on_the_project_expands_and_folds_on_their_own_screen_until_they_leave_the_Timeline()
    {
        UseLanguage("en");
        IRenderedComponent<ProjectPage> page = ShowWith(FOLDED with { CanEdit = false });

        DefaultServerAnswers.AnswerProject(Server, EXPANDED with { CanEdit = false });
        await page.Find("#timeline-fold-20").ClickAsync();

        Assert.Equal("20 | ", Asked());
        Assert.Equal(["timeline-task-20", "timeline-task-21", "timeline-task-23"], Bars(page));
        await page.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Project, DefaultServerAnswers.LAUNCH)));
        Assert.Equal("20 | ", Asked());

        await page.Find("#timeline-fold-20").ClickAsync();
        Assert.Equal(" | 20", Asked());

        Navigation.NavigateTo(ProjectLink.PathOf(DefaultServerAnswers.LAUNCH));
        Navigation.NavigateTo(ProjectLink.TimelinePathOf(DefaultServerAnswers.LAUNCH));
        page.WaitForAssertion(() => Assert.Equal(" | ", Asked()));
        Assert.True(Queries()[^1].ShouldReadSubtasks);
        Assert.Empty(Expanded());
    }

    [Fact]
    public async Task A_refused_expansion_says_why()
    {
        UseLanguage("en");
        Server.Refuse<IProjectService>(service => service.ExpandSubtasksAsync(default!, default), Refusal.ProjectChangeNotAllowed);
        IRenderedComponent<ProjectPage> page = ShowWith(FOLDED);

        await page.Find("#timeline-fold-20").ClickAsync();

        Assert.Contains("can create and change its projects", page.Find(".timeline-refusal [role=alert]").TextContent);
        Assert.Equal("false", page.Find("#timeline-fold-20").GetAttribute("aria-expanded"));
    }

    [Fact]
    public void Subtasks_expand_before_the_server_answers_and_fold_again_when_that_is_refused()
    {
        UseLanguage("en");
        TaskCompletionSource<object?> expanding = Server.Hold<IProjectService>(service => service.ExpandSubtasksAsync(default!, default));
        IRenderedComponent<ProjectPage> page = ShowWith(FOLDED with { Parents = [EXPANDED.Parents[0] with { IsExpanded = false }] });
        Assert.Equal(["timeline-task-20", "timeline-task-23"], Bars(page));

        page.Find("#timeline-fold-20").Click();

        Assert.Equal(["timeline-task-20", "timeline-task-21", "timeline-task-23"], Bars(page));
        expanding.SetException(new RefusedException(Refusal.ProjectChangeNotAllowed));
        page.WaitForAssertion(() => Assert.Equal(["timeline-task-20", "timeline-task-23"], Bars(page)));
        Assert.NotEmpty(page.FindAll(".timeline-refusal [role=alert]"));
    }

    private static IEnumerable<string?> Bars(IRenderedComponent<ProjectPage> page) => page.FindAll(".timeline-canvas .timeline-task").Select(bar => bar.Id);

    /// <summary>The count on the task with subtasks, whether it says they are expanded, and what a screen reader says for it.</summary>
    private static (string Count, string? IsExpanded, string? Words) CountOf(IRenderedComponent<ProjectPage> page, string buttonId = "#timeline-fold-20")
    {
        IElement button = page.Find(buttonId);
        return (button.TextContent.Trim(), button.GetAttribute("aria-expanded"), button.GetAttribute("aria-label"));
    }

    private IReadOnlyList<ExpandSubtasksForm> Expanded() => Server.Sent<IProjectService, ExpandSubtasksForm>(service => service.ExpandSubtasksAsync(default!, default));

    private IReadOnlyList<ProjectQuery> Queries() => Server.Sent<IProjectService, ProjectQuery>(service => service.GetProjectAsync(default!, default));

    /// <summary>The tasks the page last asked the project with as expanded and as folded on this screen.</summary>
    private string Asked() => $"{string.Join(',', Queries()[^1].ExpandedTaskIds)} | {string.Join(',', Queries()[^1].FoldedTaskIds)}";

    private IRenderedComponent<ProjectPage> ShowWith(ProjectDetail detail)
    {
        DefaultServerAnswers.AnswerProject(Server, detail);
        Navigation.NavigateTo(ProjectLink.TimelinePathOf(DefaultServerAnswers.LAUNCH));
        return Show();
    }
}
