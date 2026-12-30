using Bunit;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>Pasting several lines into the boxes that add a task or a subtask.</summary>
public sealed class PastedTasksScreenTests : LocalisedContextBase
{
    private const string LINES = "- Shade\n- Colour\n\n  1. Letter";
    private const string DATED_LINES = "Line one\nLine two @omar friday";
    private const string OFFER = "#quick-add-31-lines";

    private readonly StubBrowserClipboard _clipboard = new();
    private readonly StubBrowserElements _elements = new();

    public PastedTasksScreenTests()
    {
        Services.AddSingleton<IBrowserClipboard>(_clipboard);
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Server.Answer<ITaskService, IReadOnlyList<long>>(service => service.QuickAddManyAsync(default!, default), [301L, 302L, 303L]);
        Server.Answer<ITaskService, IReadOnlyList<long>>(service => service.AddSubtasksAsync(default!, default), [301L, 302L, 303L]);
    }

    [Theory]
    [InlineData("en", null, "Lines pasted in \u2068Polish\u2069", "Add 3 tasks", "Keep as one task")]
    [InlineData("ar", null, "الأسطر الملصقة في \u2068Polish\u2069", "إضافة 3 مهام", "إبقاؤها مهمة واحدة")]
    [InlineData("en", ProjectLink.BOARD_VIEW, "Lines pasted in \u2068Polish\u2069", "Add 3 tasks", "Keep as one task")]
    [InlineData("ar", ProjectLink.BOARD_VIEW, "الأسطر الملصقة في \u2068Polish\u2069", "إضافة 3 مهام", "إبقاؤها مهمة واحدة")]
    public async Task Lines_pasted_in_a_section_are_offered_as_tasks_first_and_added_to_it(string code, string? view, string offer, string add, string keep)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = ShowProject(view);

        await PasteAsync(page, ("quick-add-31", LINES));

        Assert.Equal(offer, page.Find(OFFER).GetAttribute("aria-label"));
        Assert.Equal([add, keep], page.FindAll($"{OFFER} button").Select(button => button.TextContent.Trim()));
        Assert.Equal("quick-add-31-lines-add", _elements.Focused[^1]);
        AssertFitsAPhone(page);

        page.Find($"{OFFER}-form").Submit();

        QuickAddManyForm sent = Assert.Single(Server.Sent<ITaskService, QuickAddManyForm>(service => service.QuickAddManyAsync(default!, default)));
        Assert.Equal((DefaultServerAnswers.LAUNCH, DefaultServerAnswers.SECTION, null), (sent.ProjectId, sent.SectionId, sent.OwnDueDate));
        Assert.Equal(["Shade", "Colour", "Letter"], sent.Names);
        Assert.Empty(page.FindAll(OFFER));
        Assert.Equal(string.Empty, page.Find("#quick-add-31").GetAttribute("value") ?? string.Empty);
        Assert.Equal("quick-add-31", _elements.Focused[^1]);
        Assert.Empty(Server.CallsTo<ITaskService>(service => service.QuickAddAsync(default!, default)));
    }

    [Theory]
    [InlineData("en", null, "3 added tasks are hidden by the filter.")]
    [InlineData("ar", null, "يخفي عامل التصفية 3 مهام مضافة.")]
    [InlineData("en", ProjectLink.BOARD_VIEW, "3 added tasks are hidden by the filter.")]
    [InlineData("ar", ProjectLink.BOARD_VIEW, "يخفي عامل التصفية 3 مهام مضافة.")]
    public async Task Lines_added_that_the_filter_hides_are_counted(string code, string? view, string words)
    {
        UseLanguage(code);
        AnswerFiltered();
        IRenderedComponent<ProjectPage> page = ShowProject(view);

        await AddLinesAsync(page);

        page.WaitForAssertion(() => Assert.Equal(words, page.Find("#quick-add-hidden-31[role=status]").TextContent.Trim()));
        Assert.Empty(page.FindAll("#quick-add-open-31"));
        AssertFitsAPhone(page);
    }

    [Fact]
    public async Task The_only_line_added_that_the_filter_hides_is_a_link_that_opens_its_task()
    {
        UseLanguage("en");
        AnswerFiltered(new TaskRow(301, "Shade", WorkStatus.ToDo, 0), new TaskRow(303, "Letter", WorkStatus.ToDo, 0));
        IRenderedComponent<ProjectPage> page = ShowProject();

        await AddLinesAsync(page);

        page.WaitForAssertion(() => Assert.Equal("Colour", page.Find("#quick-add-open-31").TextContent.Trim()));
        page.Find("#quick-add-open-31").Click();
        page.WaitForAssertion(() => Assert.Contains(302L, Server.Sent<ITaskService, long>(service => service.GetTaskAsync(0, default))));
        Assert.Empty(page.FindAll("#quick-add-hidden-31"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Lines_the_filter_hides_are_counted_whether_the_project_is_read_with_them_before_or_after_their_adding_is_answered(bool isReadBefore)
    {
        UseLanguage("en");
        ProjectDetail filtered = DefaultServerAnswers.LAUNCH_DETAIL with { Filter = TaskFilter.CompletedOnly };
        TaskCompletionSource<IReadOnlyList<long>> answer = Server.Hold<ITaskService, IReadOnlyList<long>>(service => service.QuickAddManyAsync(default!, default));
        IRenderedComponent<ListView> list = Render<ListView>(parameters => parameters.Showing(filtered));
        ShownWithChanges<ProjectDetail> changes = list.Instance.Changes;
        await PasteAsync(list, ("quick-add-31", LINES));
        Task sending = list.Find($"{OFFER}-form").SubmitAsync();
        ProjectDetail read = filtered with { };

        if (isReadBefore)
            changes.Take(read);

        answer.SetResult([301L, 302L, 303L]);
        await sending;
        changes.Take(read);
        list.Render(parameters => parameters.Add(view => view.Detail, read));

        Assert.Equal("3 added tasks are hidden by the filter.", list.Find("#quick-add-hidden-31").TextContent.Trim());
    }

    [Fact]
    public async Task Lines_added_that_no_filter_hides_say_nothing()
    {
        IRenderedComponent<ProjectPage> page = ShowProject();

        await AddLinesAsync(page);

        Assert.Empty(page.FindAll("#quick-add-hidden-31"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Keeping_them_as_one_leaves_them_joined_in_the_box_to_add_as_one_task(bool isByKey)
    {
        IRenderedComponent<ProjectPage> page = ShowProject();
        await PasteAsync(page, ("quick-add-31", LINES));

        if (isByKey)
            page.Find(OFFER).KeyDown("Escape");
        else
            page.Find($"{OFFER}-keep").Click();

        Assert.Empty(page.FindAll(OFFER));
        Assert.Equal("quick-add-31", _elements.Focused[^1]);

        page.Find("#quick-add-form-31").Submit();

        Assert.Equal("- Shade - Colour 1. Letter", Assert.Single(Server.Sent<ITaskService, QuickAddForm>(service => service.QuickAddAsync(default!, default))).Name);
        Assert.Empty(Server.CallsTo<ITaskService>(service => service.QuickAddManyAsync(default!, default)));
    }

    [Fact]
    public async Task While_the_tasks_are_being_added_nothing_keeps_the_lines_as_one()
    {
        TaskCompletionSource<IReadOnlyList<long>> answer = Server.Hold<ITaskService, IReadOnlyList<long>>(service => service.QuickAddManyAsync(default!, default));
        IRenderedComponent<ProjectPage> page = ShowProject();
        await PasteAsync(page, ("quick-add-31", LINES));

        Task sending = page.Find($"{OFFER}-form").SubmitAsync();

        Assert.Equal("quick-add-31-lines", _elements.Focused[^1]);
        Assert.True(page.Find($"{OFFER}-keep").HasAttribute("disabled"));
        page.Find(OFFER).KeyDown("Escape");
        page.Find("#quick-add-31").Input("More");
        Assert.NotEmpty(page.FindAll(OFFER));

        answer.SetResult([301L, 302L, 303L]);
        await sending;

        Assert.Empty(page.FindAll(OFFER));
        Assert.Equal("quick-add-31", _elements.Focused[^1]);
    }

    [Fact]
    public async Task Typing_on_takes_the_offer_away()
    {
        IRenderedComponent<ProjectPage> page = ShowProject();
        await PasteAsync(page, ("quick-add-31", LINES));

        page.Find("#quick-add-31").Input("- Shade - Colour 1. Letter and more");

        Assert.Empty(page.FindAll(OFFER));
    }

    [Fact]
    public async Task Lines_that_name_one_task_only_are_not_offered()
    {
        IRenderedComponent<ProjectPage> page = ShowProject();

        await PasteAsync(page, ("quick-add-31", "- Shade\n-\n"));

        Assert.Empty(page.FindAll(OFFER));
    }

    [Theory]
    [InlineData("en", 101, 1, "Add at most 100 tasks at once.")]
    [InlineData("ar", 101, 1, "أضف 100 مهمة على الأكثر في المرة الواحدة.")]
    [InlineData("en", 2, 501, "Each line becomes a task’s name, which can have up to 500 characters.")]
    [InlineData("ar", 2, 501, "يصبح كل سطر اسم مهمة، ولا يزيد الاسم على 500 حرف.")]
    public async Task Too_many_lines_or_one_too_long_are_refused_at_once_and_can_only_be_kept_as_one(string code, int lines, int length, string refusal)
    {
        UseLanguage(code);
        IRenderedComponent<ProjectPage> page = ShowProject();

        await PasteAsync(page, ("quick-add-31", string.Join('\n', Enumerable.Repeat(new string('x', length), lines))));

        Assert.Equal(refusal, page.Find($"{OFFER} [role=alert]").TextContent);
        Assert.Equal("quick-add-31-lines-keep", Assert.Single(page.FindAll($"{OFFER} button")).Id);
        Assert.Equal("quick-add-31-lines-keep", _elements.Focused[^1]);
        AssertFitsAPhone(page);
    }

    [Fact]
    public async Task A_refusal_of_the_server_shows_and_keeps_the_offer()
    {
        Server.Refuse<ITaskService>(service => service.QuickAddManyAsync(default!, default), Refusal.ProjectChangeNotAllowed);
        IRenderedComponent<ProjectPage> page = ShowProject();
        await PasteAsync(page, ("quick-add-31", LINES));

        page.Find($"{OFFER}-form").Submit();

        Assert.NotEmpty(page.FindAll($"{OFFER}-add"));
        Assert.NotEmpty(page.Find(OFFER).QuerySelectorAll(".text-error, [role=alert]"));
        Assert.Equal("quick-add-31-lines-form", Assert.Single(_elements.RefusalsGoneTo));
        Assert.False(page.Find($"{OFFER}-keep").HasAttribute("disabled"));
    }

    [Theory]
    [InlineData("en", "Lines pasted as subtasks", "Add 3 tasks")]
    [InlineData("ar", "الأسطر الملصقة مهام فرعية", "إضافة 3 مهام")]
    public async Task Lines_pasted_in_the_subtasks_of_the_pane_become_subtasks(string code, string offer, string add)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(shown => shown.TaskId, DefaultServerAnswers.REVIEW_TASK));

        await PasteAsync(pane, (AddSubtask.FIELD_ID, LINES));

        Assert.Equal(offer, pane.Find("#subtask-name-lines").GetAttribute("aria-label"));
        Assert.Equal(add, pane.Find("#subtask-name-lines-add").TextContent.Trim());
        AssertFitsAPhone(pane);

        pane.Find("#subtask-name-lines-form").Submit();

        NewSubtasksForm sent = Assert.Single(Server.Sent<ITaskService, NewSubtasksForm>(service => service.AddSubtasksAsync(default!, default)));
        Assert.Equal(DefaultServerAnswers.REVIEW_TASK, sent.ParentId);
        Assert.Equal(["Shade", "Colour", "Letter"], sent.Names);
        Assert.Empty(pane.FindAll("#subtask-name-lines"));
    }

    [Fact]
    public async Task What_the_joined_lines_say_shows_only_once_they_are_kept_as_one_task()
    {
        Server.Answer<ITaskService, NewTaskReach>(service => service.GetNewTaskReachAsync(0, default), new NewTaskReach([DefaultServerAnswers.OMAR], true));
        IRenderedComponent<ProjectPage> page = ShowProject();
        await PasteAsync(page, ("quick-add-31", DATED_LINES));

        Assert.NotEmpty(page.FindAll(OFFER));
        Assert.Empty(page.FindAll("#quick-add-31-parts"));

        page.Find($"{OFFER}-keep").Click();

        page.WaitForElement("#quick-add-31-parts-keep-day");
        Assert.NotEmpty(page.FindAll("#quick-add-31-parts-keep-person"));
        page.Find("#quick-add-form-31").Submit();
        QuickAddForm sent = Assert.Single(Server.Sent<ITaskService, QuickAddForm>(service => service.QuickAddAsync(default!, default)));
        Assert.Equal(("Line one Line two", DefaultServerAnswers.OMAR.Id, true), (sent.Name, sent.AssigneeId, sent.DueDate is not null));
    }

    [Fact]
    public async Task What_the_joined_lines_say_of_a_subtask_shows_only_once_the_offer_is_gone()
    {
        Server.Answer<ITaskService, NewTaskReach>(service => service.GetNewSubtaskReachAsync(0, default), new NewTaskReach([DefaultServerAnswers.OMAR], true));
        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(shown => shown.TaskId, DefaultServerAnswers.REVIEW_TASK));
        await PasteAsync(pane, (AddSubtask.FIELD_ID, DATED_LINES));

        Assert.NotEmpty(pane.FindAll("#subtask-name-lines"));
        Assert.Empty(pane.FindAll("#subtask-name-parts"));

        pane.Find("#subtask-name").Input("Line one Line two @omar friday");

        Assert.Empty(pane.FindAll("#subtask-name-lines"));
        pane.WaitForElement("#subtask-name-parts-keep-day");
    }

    private IRenderedComponent<ProjectPage> ShowProject(string? view = null)
    {
        if (view is not null)
            Services.GetRequiredService<NavigationManager>().NavigateTo(ProjectLink.BoardPathOf(DefaultServerAnswers.LAUNCH));

        return Render<ProjectPage>(parameters => parameters.Add(page => page.ProjectId, DefaultServerAnswers.LAUNCH));
    }

    /// <summary>Has the server answer the project, each time anew, with only <paramref name="shown" /> passing its filter.</summary>
    private void AnswerFiltered(params TaskRow[] shown)
    {
        ProjectDetail launch = DefaultServerAnswers.LAUNCH_DETAIL;
        Server.Answer<IProjectService, ProjectDetail>(service => service.GetProjectAsync(default!, default),
            () => launch with { Filter = TaskFilter.CompletedOnly, Sections = [launch.Sections[0], launch.Sections[1] with { Tasks = shown }] });
    }

    /// <summary>Pastes lines into the adding row of the section Polish and adds a task for each.</summary>
    private async Task AddLinesAsync(IRenderedComponent<ProjectPage> page)
    {
        await PasteAsync(page, ("quick-add-31", LINES));
        await page.Find($"{OFFER}-form").SubmitAsync();
    }

    /// <summary>Pastes lines into an empty box, which then shows them joined.</summary>
    private Task PasteAsync<TComponent>(IRenderedComponent<TComponent> screen, (string BoxId, string Lines) pasted) where TComponent : IComponent
    {
        screen.Find($"#{pasted.BoxId}").Change(string.Join(' ', pasted.Lines.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)));
        return screen.InvokeAsync(() => _clipboard.PasteLinesAsync(pasted.BoxId, pasted.Lines));
    }
}
