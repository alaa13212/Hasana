using Bunit;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>Pasting several lines into the boxes that add a task or a subtask.</summary>
public sealed class PastedTasksScreenTests : LocalisedContextBase
{
    private const string LINES = "- Shade\n- Colour\n\n  1. Letter";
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
        Assert.Equal("quick-add-31-lines-add", _elements.Focused[^1]);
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

    private IRenderedComponent<ProjectPage> ShowProject(string? view = null)
    {
        if (view is not null)
            Services.GetRequiredService<NavigationManager>().NavigateTo(ProjectLink.BoardPathOf(DefaultServerAnswers.LAUNCH));

        return Render<ProjectPage>(parameters => parameters.Add(page => page.ProjectId, DefaultServerAnswers.LAUNCH));
    }

    /// <summary>Pastes lines into an empty box, which then shows them joined.</summary>
    private Task PasteAsync<TComponent>(IRenderedComponent<TComponent> screen, (string BoxId, string Lines) pasted) where TComponent : IComponent
    {
        screen.Find($"#{pasted.BoxId}").Change(string.Join(' ', pasted.Lines.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)));
        return screen.InvokeAsync(() => _clipboard.PasteLinesAsync(pasted.BoxId, pasted.Lines));
    }
}
