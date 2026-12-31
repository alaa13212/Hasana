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
        AnswerSuggestions(CAPE);
        FilterCondition condition = new() { Field = FilterField.RelatedTo, Operator = FilterOperator.Is };
        IRenderedComponent<FilterTaskList> list = RenderFilterList(condition);
        Assert.Single(list.FindAll("[role=option]"));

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

        IRenderedComponent<FilterTaskList> list = RenderFilterList(new FilterCondition { Field = FilterField.RelatedTo, Operator = FilterOperator.Is, Values = ["31"] });

        Assert.Equal(CAPE.Name, Assert.Single(list.FindAll("[role=option]")).TextContent.Trim());
        Assert.Equal(ENGLISH_REASON, list.Find("#tasks-none").TextContent.Trim());
    }

    private IRenderedComponent<FilterTaskList> RenderFilterList(FilterCondition condition) => Render<FilterTaskList>(parameters => parameters
        .Add(shown => shown.Id, "tasks")
        .Add(shown => shown.Label, "Related to")
        .Add(shown => shown.Condition, condition));

    private void AnswerSuggestions(SearchSuggestion found) =>
        Server.Answer<ISearchService, IReadOnlyList<SearchSuggestion>>(service => service.SuggestAsync(default!, default), [found]);

    private void RefuseSuggestions() =>
        Server.Refuse<ISearchService, IReadOnlyList<SearchSuggestion>>(service => service.SuggestAsync(default!, default), Refusal.NoConnection);
}
