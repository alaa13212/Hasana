using Bunit;
using Hasana.Application.Activity;
using Hasana.Application.Filtering;
using Hasana.Application.People;
using Hasana.Application.Search;
using Hasana.Application.Settings;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Microsoft.Extensions.DependencyInjection;
using Hasana.Server.Client.Tests.Extensions;

namespace Hasana.Server.Client.Tests;

public sealed class RelatedTaskScreenTests : LocalisedContextBase
{
    private static readonly DateOnly DUE = new(2026, 12, 25);

    private static readonly RelatedTasksView RELATED = new(
    [
        new RelatedTaskView(107, 7, "Rig the cape", WorkStatus.InProgress, DueDate: DUE, CanRemove: true, StartDate: DUE.AddDays(-3), IsLate: true),
        new RelatedTaskView(108, 8, "Colour the mask", WorkStatus.ToDo, CanRemove: true),
        new RelatedTaskView(109, 9, "Draw the boots", WorkStatus.Done, CanRemove: true),
        new RelatedTaskView(110, null, null, CanRemove: true),
    ], 1, 3);

    public RelatedTaskScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IChangeFeed>(new StubChangeFeed());
    }

    [Theory]
    [InlineData("en", "Related tasks", "1 of 3 completed", "Private task")]
    [InlineData("ar", "المهام المرتبطة", "1 من 3 مكتملة", "مهمة خاصة")]
    public void The_task_pane_lists_related_tasks_in_order_with_the_count_and_a_private_task_with_nothing_else(string code, string heading, string progress, string privateTask)
    {
        UseLanguage(code);
        Answer(RELATED, canEdit: true);

        IRenderedComponent<TaskPane> pane = OpenPane();

        Assert.Contains(heading, pane.Find("#related-tasks-section h3").TextContent);
        Assert.Equal(progress, pane.Find("#related-progress").TextContent);
        IReadOnlyList<string> rows = pane.FindAll("#related-tasks .list-row").Select(row => row.TextContent).ToList();
        Assert.Equal(4, rows.Count);
        Assert.Contains("Rig the cape", rows[0]);
        Assert.Contains($"{DUE.AddDays(-3).Day} – {Written(DUE)}", rows[0]);
        Assert.Equal(Written(DUE), pane.Find("#related-tasks .related-dates .text-error").TextContent);
        Assert.Contains("Colour the mask", rows[1]);
        Assert.Contains("Draw the boots", rows[2]);
        Assert.Contains(privateTask, rows[3]);
        Assert.DoesNotContain("button.link", pane.FindAll("#related-tasks .list-row")[3].InnerHtml);
        Assert.Empty(pane.FindAll("[id^=related-open-1]"));
        AssertFitsAPhone(pane);
    }

    [Fact]
    public void A_reader_who_may_not_change_the_task_sees_the_list_without_a_picker_or_remove_buttons()
    {
        Answer(new RelatedTasksView([.. RELATED.Items.Select(item => item with { CanRemove = false })], 1, 3), canEdit: false);

        IRenderedComponent<TaskPane> pane = OpenPane();

        Assert.Equal(4, pane.FindAll("#related-tasks .list-row").Count);
        Assert.Empty(pane.FindAll("#related-picker"));
        Assert.Empty(pane.FindAll("[id^=related-remove-]"));
    }

    [Fact]
    public void A_reader_who_may_change_only_a_linked_task_can_take_off_that_link_and_no_other_and_has_no_picker()
    {
        Answer(new RelatedTasksView([RELATED.Items[0], RELATED.Items[1] with { CanRemove = false }, RELATED.Items[3] with { CanRemove = false }], 0, 2), canEdit: false);

        IRenderedComponent<TaskPane> pane = OpenPane();
        pane.Find("#related-remove-107").Click();

        pane.WaitForAssertion(() =>
        {
            UnrelateTaskForm sent = Assert.Single(Server.Sent<IRelatedTaskService, UnrelateTaskForm>(service => service.UnrelateAsync(default!, default)));
            Assert.Equal((1L, 107L), (sent.TaskId, sent.LinkId));
        });
        Assert.Equal(["related-remove-107"], pane.FindAll("[id^=related-remove-]").Select(button => button.Id!));
        Assert.Empty(pane.FindAll("#related-picker"));
    }

    [Fact]
    public void A_task_without_related_tasks_shows_the_section_only_once_someone_who_may_adds_one()
    {
        Answer(RelatedTasksView.None, canEdit: false);
        Assert.Empty(OpenPane().FindAll("#related-tasks-section, #add-related"));

        Answer(RelatedTasksView.None, canEdit: true);
        IRenderedComponent<TaskPane> editor = OpenPane();
        Assert.Empty(editor.FindAll("#related-tasks-section"));
        editor.Find("#add-related").Click();
        Assert.Equal("No related tasks yet.", editor.Find("#related-tasks-none").TextContent);
        Assert.Empty(editor.FindAll("#related-progress"));
        Assert.Single(editor.FindAll("#related-picker"));
    }

    [Theory]
    [InlineData("en", "Add related task…")]
    [InlineData("ar", "أضف مهمة مرتبطة…")]
    public void Typing_in_the_picker_lists_tasks_to_relate_and_picking_one_relates_it(string code, string placeholder)
    {
        UseLanguage(code);
        Answer(RELATED, canEdit: true);
        Server.Answer<IRelatedTaskService, IReadOnlyList<SearchSuggestion>>(service => service.FindRelatableAsync(default!, default),
            [new SearchSuggestion(31, "Sew the cape", "Spring release"), new SearchSuggestion(32, "Cape study")]);
        IRenderedComponent<TaskPane> pane = OpenPane();

        Assert.Equal(placeholder, pane.Find("#related-picker-text").GetAttribute("placeholder"));
        pane.Find("#related-picker-text").Input("cape");

        pane.WaitForAssertion(() =>
        {
            RelatableQuery asked = Assert.Single(Server.Sent<IRelatedTaskService, RelatableQuery>(service => service.FindRelatableAsync(default!, default)));
            Assert.Equal((1L, "cape"), (asked.TaskId, asked.Text));
            Assert.Equal(["Sew the cape", "Cape study"], pane.FindAll("#related-picker-results .font-medium").Select(name => name.TextContent));
        });
        pane.Find("#related-picker-pick-31").Click();

        pane.WaitForAssertion(() =>
        {
            RelateTaskForm sent = Assert.Single(Server.Sent<IRelatedTaskService, RelateTaskForm>(service => service.RelateAsync(default!, default)));
            Assert.Equal((1L, 31L), (sent.TaskId, sent.RelatedId));
            Assert.Empty(pane.FindAll("#related-picker-results"));
        });
    }

    [Theory]
    [InlineData("#related-picker-text")]
    [InlineData("#related-picker-pick-31")]
    public void Escape_in_the_open_results_closes_only_them(string pressedIn)
    {
        Answer(RELATED, canEdit: true);
        Server.Answer<IRelatedTaskService, IReadOnlyList<SearchSuggestion>>(service => service.FindRelatableAsync(default!, default), [new SearchSuggestion(31, "Sew the cape")]);
        IRenderedComponent<TaskPane> pane = OpenPane();
        Assert.False(pane.Find("#related-picker").HasAttribute("data-closes-on-escape"));
        pane.Find("#related-picker-text").Input("cape");
        Assert.True(pane.Find("#related-picker").HasAttribute("data-closes-on-escape"));

        pane.Find(pressedIn).KeyDown("Escape");

        Assert.Empty(pane.FindAll("#related-picker-results"));
        Assert.False(pane.Find("#related-picker").HasAttribute("data-closes-on-escape"));
        Assert.Single(pane.FindAll("#task-pane"));
    }

    [Fact]
    public void The_picker_says_when_no_task_matches_and_remove_takes_a_related_task_away()
    {
        UseLanguage("en");
        Answer(RELATED, canEdit: true);
        IRenderedComponent<TaskPane> pane = OpenPane();

        pane.Find("#related-picker-text").Input("zzz");
        pane.WaitForAssertion(() => Assert.Equal("No task matches “zzz”.", pane.Find("#related-picker-none").TextContent));

        pane.Find("#related-remove-108").Click();
        pane.WaitForAssertion(() =>
        {
            UnrelateTaskForm sent = Assert.Single(Server.Sent<IRelatedTaskService, UnrelateTaskForm>(service => service.UnrelateAsync(default!, default)));
            Assert.Equal((1L, 108L), (sent.TaskId, sent.LinkId));
            Assert.Single(pane.FindAll("#related-remove-110"));
        });
    }

    [Fact]
    public void A_private_related_task_is_taken_off_by_its_link_without_its_id()
    {
        Answer(new RelatedTasksView([new RelatedTaskView(110, null, null, CanRemove: true)], 0, 0), canEdit: true);

        IRenderedComponent<TaskPane> pane = OpenPane();
        pane.Find("#related-remove-110").Click();

        pane.WaitForAssertion(() => Assert.Equal(110, Assert.Single(Server.Sent<IRelatedTaskService, UnrelateTaskForm>(service => service.UnrelateAsync(default!, default))).LinkId));
        Assert.Empty(pane.FindAll("#related-progress"));
    }

    [Theory]
    [InlineData("en", ActivityKind.RelatedTaskAdded, "related the task “Rig the cape” to this one")]
    [InlineData("ar", ActivityKind.RelatedTaskAdded, "ربط المهمة «Rig the cape» بهذه المهمة")]
    [InlineData("en", ActivityKind.RelatedTaskRemoved, "stopped relating the task “Rig the cape” to this one")]
    [InlineData("ar", ActivityKind.RelatedTaskRemoved, "أزال ارتباط المهمة «Rig the cape» بهذه المهمة")]
    public void The_activity_sentence_names_the_related_task_in_each_language(string code, ActivityKind kind, string words)
    {
        UseLanguage(code);

        IRenderedComponent<ActivitySentence> sentence = Render<ActivitySentence>(parameters => parameters.Add(component => component.Entry, Entry(kind, "Rig the cape")));

        Assert.Contains(words, TextOf(sentence));
    }

    [Theory]
    [InlineData("en", "related the task “Private task” to this one")]
    [InlineData("ar", "ربط المهمة «مهمة خاصة» بهذه المهمة")]
    public void The_activity_sentence_calls_a_task_the_reader_may_not_read_private(string code, string words)
    {
        UseLanguage(code);

        IRenderedComponent<ActivitySentence> sentence = Render<ActivitySentence>(parameters => parameters.Add(component => component.Entry, Entry(ActivityKind.RelatedTaskAdded, null)));

        Assert.Contains(words, TextOf(sentence));
    }

    [Theory]
    [InlineData("en", "Related to")]
    [InlineData("ar", "مرتبطة بـ")]
    public void The_filter_builder_picks_tasks_for_a_Related_to_condition_and_names_them(string code, string field)
    {
        UseLanguage(code);
        Server.Answer<ISearchService, SearchNames>(service => service.NameAsync(default!, default), new SearchNames([new SearchName(FilterValueType.Task, 7, "Rig the cape")]));
        Server.Answer<ISearchService, IReadOnlyList<SearchSuggestion>>(service => service.SuggestAsync(default!, default), [new SearchSuggestion(8, "Colour the mask")]);
        FilterCondition condition = new() { Field = FilterField.RelatedTo, Operator = FilterOperator.Is, Values = ["7"] };
        int changes = 0;

        IRenderedComponent<FilterConditionRow> editor = Render<FilterConditionRow>(parameters => parameters
            .Add(component => component.Id, "f")
            .Add(component => component.Condition, condition)
            .Add(component => component.Setup, new FilterEditorSetup(new FilterChoices([], [], [], [], [], [], []), IsInProject: false))
            .Add(component => component.OnChanged, () => changes++));

        Assert.Contains(field, editor.Find("#f-field").TextContent);
        Assert.Equal("Rig the cape", editor.Find("#f-tasks .badge .truncate").TextContent.Trim());
        editor.Find("#f-tasks-picker-text").Input("mask");
        Assert.Equal(SearchOperator.Related, Assert.Single(Server.Sent<ISearchService, SearchSuggestForm>(service => service.SuggestAsync(default!, default))).Operator);
        editor.Find("#f-tasks-picker-pick-8").Click();

        Assert.Equal(["7", "8"], condition.Values);
        Assert.Equal(1, changes);
        editor.Find("#f-tasks .badge button").Click();
        Assert.Equal(["8"], condition.Values);
    }

    /// <summary>Renders the pane and waits until its task has loaded and the editors take input, as a person would before acting.</summary>
    private IRenderedComponent<TaskPane> OpenPane()
    {
        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(component => component.TaskId, 1));
        pane.WaitForElement(".task-properties");
        return WaitUntilEditable(pane);
    }

    private static string TextOf(IRenderedComponent<ActivitySentence> sentence) => string.Concat(sentence.Nodes.Select(node => node.TextContent));

    private static ActivityView Entry(ActivityKind kind, string? name) =>
        new(new PersonSummary(1, "Omar", "omar@example.com").AsActor(), default, kind, null, name, null);

    private void Answer(RelatedTasksView related, bool canEdit)
    {
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), Detail(related, canEdit));
        Server.Answer<IOrganisationSettingsService, OrganisationSettings>(service => service.GetAsync(default), new OrganisationSettings());
    }

    private static TaskDetail Detail(RelatedTasksView related, bool canEdit) =>
        DefaultServerAnswers.BARE_TASK_DETAIL with { CanEdit = canEdit, RelatedTasks = related };
}
