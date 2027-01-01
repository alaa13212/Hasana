using Bunit;
using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Application.Search;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class SearchPickerTests : LocalisedContextBase
{
    private const string ENGLISH_REASON = "There is no connection, so this is not possible now.";
    private const string ARABIC_REASON = "لا يوجد اتصال، فلا يمكن فعل هذا الآن.";

    private static readonly SearchSuggestion CAPE = new(31, "Sew the cape");
    private static readonly SearchSuggestion MASK = new(32, "Colour the mask");
    private static readonly SearchSuggestion BOOTS = new(33, "Draw the boots");

    public SearchPickerTests() => Services.AddSingleton<IBrowserElements>(new StubBrowserElements());

    [Theory]
    [InlineData("en", ENGLISH_REASON)]
    [InlineData("ar", ARABIC_REASON)]
    public void A_refused_search_leaves_nothing_to_pick_and_says_why_until_one_is_answered(string code, string reason)
    {
        UseLanguage(code);
        bool isRefused = false;
        IReadOnlyList<SearchSuggestion> found = [CAPE];
        SearchSuggestion? picked = null;
        IRenderedComponent<TaskPicker> picker = Render<TaskPicker>(parameters => parameters
            .Add(shown => shown.Id, "task")
            .Add(shown => shown.Label, "Task")
            .Add(shown => shown.Placeholder, "Find a task")
            .Add(shown => shown.EmptyText, "No tasks yet")
            .Add(shown => shown.Find, _ => isRefused ? Task.FromException<IReadOnlyList<SearchSuggestion>>(new RefusedException(Refusal.NoConnection)) : Task.FromResult(found))
            .Add(shown => shown.OnPick, task => picked = task));
        picker.SearchFor("task", "cape");
        Assert.Single(picker.FindAll(".picker-option"));

        isRefused = true;
        picker.Find("#task-search").Input("mask");
        picker.Find("#task-search").KeyDown("Enter");

        Assert.Null(picked);
        Assert.Empty(picker.FindAll(".picker-option"));
        Assert.Equal(reason, picker.Find("#task-none").TextContent.Trim());

        (isRefused, found) = (false, [MASK]);
        picker.Find("#task-search").Input("the mask");
        Assert.Empty(picker.FindAll("#task-none"));
        picker.Find("#task-search").KeyDown("Enter");
        Assert.Equal(MASK, picked);
    }

    [Theory]
    [InlineData("en", ENGLISH_REASON)]
    [InlineData("ar", ARABIC_REASON)]
    public void A_refused_search_for_the_tasks_of_a_filter_leaves_nothing_to_pick_and_says_why_until_one_is_answered(string code, string reason)
    {
        UseLanguage(code);
        FilterCondition condition = RelatedTo();
        IRenderedComponent<FilterTaskList> list = RenderFilterList(condition, CAPE);
        Assert.Equal(["tasks--none", "tasks-31"], list.FindAll("[role=option]").Select(option => option.Id));

        RefuseSuggestions();
        list.Find("#tasks-search").Input("mask");
        list.Find("#tasks-search").KeyDown("Enter");

        Assert.Empty(condition.Values);
        Assert.Empty(list.FindAll("[role=option]"));
        Assert.Equal(reason, list.Find("#tasks-none").TextContent.Trim());

        AnswerSuggestions(MASK);
        list.Find("#tasks-search").Input("the mask");
        Assert.Empty(list.FindAll("#tasks-none"));
        list.Find("#tasks-search").KeyDown("Enter");
        Assert.Equal(["32"], condition.Values);
    }

    [Fact]
    public void A_filter_whose_first_search_is_refused_lists_the_tasks_picked_and_says_why_there_are_no_others()
    {
        UseLanguage("en");
        Server.Answer<ISearchService, SearchNames>(service => service.NameAsync(default!, default), new SearchNames([new SearchName(FilterValueType.Task, 31, CAPE.Name)]));
        RefuseSuggestions();

        IRenderedComponent<FilterTaskList> list = RenderFilterList(RelatedTo("31"));

        Assert.Equal(CAPE.Name, Assert.Single(list.FindAll("[role=option]")).TextContent.Trim());
        Assert.Equal(ENGLISH_REASON, list.Find("#tasks-none").TextContent.Trim());
    }

    [Fact]
    public async Task Enter_before_the_tasks_of_a_filter_are_found_picks_the_first_of_them_and_none_found_earlier()
    {
        FilterCondition condition = RelatedTo();
        IRenderedComponent<FilterTaskList> list = RenderFilterList(condition, CAPE);
        TaskCompletionSource<IReadOnlyList<SearchSuggestion>> answer = HoldSuggestions();
        Task typing = list.Find("#tasks-search").InputAsync("mask");

        await list.Find("#tasks-search").KeyDownAsync("Enter");
        Assert.Empty(condition.Values);

        answer.SetResult([MASK]);
        await typing;
        list.WaitForAssertion(() => Assert.Equal(["32"], condition.Values));
    }

    [Theory]
    [InlineData(AfterEnter.Refused)]
    [InlineData(AfterEnter.TypedOn)]
    [InlineData(AfterEnter.Moved)]
    public async Task An_Enter_waiting_for_the_tasks_of_a_filter_picks_nothing_once_the_search_is_refused_or_the_person_goes_on(AfterEnter after)
    {
        FilterCondition condition = RelatedTo();
        IRenderedComponent<FilterTaskList> list = RenderFilterList(condition, CAPE);
        TaskCompletionSource<IReadOnlyList<SearchSuggestion>> answer = HoldSuggestions();
        Task typing = list.Find("#tasks-search").InputAsync("mask");
        await list.Find("#tasks-search").KeyDownAsync("Enter");

        if (after == AfterEnter.TypedOn)
            typing = Task.WhenAll(typing, list.Find("#tasks-search").InputAsync("masks"));
        else if (after == AfterEnter.Moved)
            await list.Find("#tasks-search").KeyDownAsync("ArrowDown");

        if (after == AfterEnter.Refused)
            answer.SetException(new RefusedException(Refusal.NoConnection));
        else
            answer.SetResult([MASK]);
        await typing;
        list.WaitForElement(after == AfterEnter.Refused ? "#tasks-none" : "#tasks-32");
        await list.InvokeAsync(() => { });

        Assert.Empty(condition.Values);
    }

    [Fact]
    public async Task An_option_the_person_moved_to_is_picked_while_a_search_is_still_awaited()
    {
        FilterCondition condition = RelatedTo();
        IRenderedComponent<FilterTaskList> list = RenderFilterList(condition, CAPE, MASK);
        TaskCompletionSource<IReadOnlyList<SearchSuggestion>> answer = HoldSuggestions();
        Task typing = list.Find("#tasks-search").InputAsync("mask");

        await list.Find("#tasks-search").KeyDownAsync("ArrowDown");
        await list.Find("#tasks-search").KeyDownAsync("Enter");
        Assert.Equal(["32"], condition.Values);

        answer.SetResult([CAPE]);
        await typing;
        Assert.Equal(["32"], condition.Values);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_highlight_stays_on_the_option_the_person_moved_to_or_clicked_when_the_tasks_found_change(bool isClicked)
    {
        FilterCondition condition = RelatedTo();
        IRenderedComponent<FilterTaskList> list = RenderFilterList(condition, CAPE, MASK);
        TaskCompletionSource<IReadOnlyList<SearchSuggestion>> answer = HoldSuggestions();
        Task typing = list.Find("#tasks-search").InputAsync("the");
        if (isClicked)
            await list.Find("#tasks-32").ClickAsync();
        else
            await list.Find("#tasks-search").KeyDownAsync("ArrowDown");

        answer.SetResult([MASK, BOOTS, CAPE]);
        await typing;
        list.WaitForElement("#tasks-33");

        Assert.Equal("tasks-32", list.Find("#tasks-search").GetAttribute("aria-activedescendant"));
        await list.Find("#tasks-search").KeyDownAsync("Enter");
        Assert.Equal(isClicked ? [] : ["32"], condition.Values);
    }

    [Fact]
    public async Task The_first_task_found_is_highlighted_when_the_one_the_person_moved_to_is_not_among_them()
    {
        IRenderedComponent<FilterTaskList> list = RenderFilterList(RelatedTo(), CAPE, MASK);
        TaskCompletionSource<IReadOnlyList<SearchSuggestion>> answer = HoldSuggestions();
        Task typing = list.Find("#tasks-search").InputAsync("boots");
        await list.Find("#tasks-search").KeyDownAsync("ArrowDown");

        answer.SetResult([BOOTS, CAPE]);
        await typing;
        list.WaitForElement("#tasks-33");

        Assert.Equal("tasks-33", list.Find("#tasks-search").GetAttribute("aria-activedescendant"));
    }

    private static FilterCondition RelatedTo(params string[] taskIds) => new() { Field = FilterField.RelatedTo, Operator = FilterOperator.Is, Values = [.. taskIds] };

    /// <summary>Renders the list of a filter whose first search found <paramref name="found" />.</summary>
    private IRenderedComponent<FilterTaskList> RenderFilterList(FilterCondition condition, params SearchSuggestion[] found)
    {
        AnswerSuggestions(found);
        return RenderFilterList(condition);
    }

    private IRenderedComponent<FilterTaskList> RenderFilterList(FilterCondition condition) => Render<FilterTaskList>(parameters => parameters
        .Add(shown => shown.Id, "tasks")
        .Add(shown => shown.Label, "Related to")
        .Add(shown => shown.Condition, condition));

    private void AnswerSuggestions(params SearchSuggestion[] found) =>
        Server.Answer<ISearchService, IReadOnlyList<SearchSuggestion>>(service => service.SuggestAsync(default!, default), found);

    private TaskCompletionSource<IReadOnlyList<SearchSuggestion>> HoldSuggestions() =>
        Server.Hold<ISearchService, IReadOnlyList<SearchSuggestion>>(service => service.SuggestAsync(default!, default));

    private void RefuseSuggestions() =>
        Server.Refuse<ISearchService, IReadOnlyList<SearchSuggestion>>(service => service.SuggestAsync(default!, default), Refusal.NoConnection);

    /// <summary>What happens after Enter is pressed while a search is awaited.</summary>
    public enum AfterEnter
    {
        Refused,
        TypedOn,
        Moved,
    }
}
