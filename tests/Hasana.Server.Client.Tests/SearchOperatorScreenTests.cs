using Bunit;
using Bunit.TestDoubles;
using Hasana.Application.Filtering;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Search;
using Hasana.RemoteService;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>Typed operators, their suggestions and chips, the scope chip and the link of a search.</summary>
public sealed class SearchOperatorScreenTests : LocalisedContextBase
{
    private const long MONA = 8;
    private const long SPRING = 5;
    private const long ART = 3;

    private readonly FakeTimeProvider _clock = new();
    private readonly StubChangeFeed _feed = new();

    private BunitNavigationManager Navigation => Services.GetRequiredService<BunitNavigationManager>();

    private SearchQuery Address => SearchAddress.Read(new Uri(Navigation.Uri).Query);

    public SearchOperatorScreenTests()
    {
        Services.AddSingleton<TimeProvider>(_clock);
        Services.AddSingleton<IChangeFeed>(_feed);
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Server.Answer<ISearchService, SearchResults>(service => service.SearchAsync(default!, default), SearchResults.Empty);
        Server.Answer<ISearchService, SearchNames>(service => service.NameAsync(default!, default), new SearchNames(
        [
            new SearchName(FilterValueType.Person, MONA, "Mona Al-Saud"),
            new SearchName(FilterValueType.Project, SPRING, "Spring release"),
            new SearchName(FilterValueType.Team, ART, "Art"),
            new SearchName(FilterValueType.Project, 99, null),
        ]));
    }

    [Theory]
    [InlineData("en", "assignee:me", "Assignee: Me")]
    [InlineData("ar", "assignee:me", "المكلَّف: أنا")]
    [InlineData("ar", "المكلف:me", "المكلَّف: أنا")]
    public void A_typed_operator_with_a_value_that_needs_no_lookup_becomes_a_chip_once_it_is_settled_and_leaves_the_words(string code, string typed, string chip)
    {
        UseLanguage(code);
        IRenderedComponent<SearchBox> box = Render<SearchBox>();

        box.Find("#search-box").Input($"fix {typed} bug");
        _clock.Advance(TimeSpan.FromSeconds(1));

        box.WaitForAssertion(() => Assert.Equal(("fix bug", FilterField.Assignee), (Address.Text, Assert.Single(Address.Where!.Conditions).Field)));
        AssertChips(box, chip);
    }

    [Theory]
    [InlineData("en", "Status: Open", "Open", "Done", "Blocked", "Blocking", "Milestone", "Outside", "Late (excluding review wait)")]
    [InlineData("ar", "الحالة: مفتوحة", "مفتوحة", "مكتملة", "بانتظار مهمة أخرى", "تعترض مهام", "علم", "خارجي", "متأخرة (دون انتظار المراجعة)")]
    public void The_open_and_done_values_show_as_a_chip_that_says_so(string code, string chip, string open, string done, string blocked, string blocking, string milestone, string outside, string late)
    {
        UseLanguage(code);
        IRenderedComponent<SearchBox> box = Render<SearchBox>();

        box.Find("#search-box").Input("is:");

        box.WaitForAssertion(() => Assert.Equal([open, done, blocked, blocking, milestone, outside, late], box.FindAll("#search-suggestions button").Select(button => button.TextContent.Trim())));
        Assert.Empty(Server.CallsTo<ISearchService>(service => service.SuggestAsync(default!, default)));
        box.Find("#search-suggestion-0").Click();
        AssertChips(box, chip);
    }

    [Theory]
    [InlineData("en", "is:blocked", FilterField.Blocked, "Blocked")]
    [InlineData("en", "is:blocking", FilterField.Blocking, "Blocking")]
    [InlineData("ar", "الحالة:blocked", FilterField.Blocked, "بانتظار مهمة أخرى")]
    [InlineData("ar", "الحالة:blocking", FilterField.Blocking, "تعترض مهام")]
    [InlineData("en", "is:milestone", FilterField.Milestone, "Milestone")]
    [InlineData("ar", "الحالة:milestone", FilterField.Milestone, "علم")]
    [InlineData("en", "is:outside", FilterField.Outside, "Outside")]
    [InlineData("ar", "الحالة:outside", FilterField.Outside, "خارجي")]
    [InlineData("en", "is:late", FilterField.Late, "Late (excluding review wait)")]
    [InlineData("ar", "الحالة:late", FilterField.Late, "متأخرة (دون انتظار المراجعة)")]
    public void Blocked_and_blocking_are_typed_and_show_as_chips_with_their_label_alone(string code, string typed, FilterField field, string chip)
    {
        UseLanguage(code);
        IRenderedComponent<SearchBox> box = Render<SearchBox>();

        box.Find("#search-box").Input($"{typed} ");
        _clock.Advance(TimeSpan.FromSeconds(1));

        AssertChips(box, chip);
        Assert.Equal(field, Assert.Single(Address.Where!.Conditions).Field);
    }

    [Fact]
    public void Due_values_are_suggested_by_their_words_and_make_a_date_chip()
    {
        UseLanguage("en");
        IRenderedComponent<SearchBox> box = Render<SearchBox>();

        box.Find("#search-box").Input("due:next");
        box.WaitForAssertion(() => Assert.Equal(["Next week", "Next month"], box.FindAll("#search-suggestions button").Select(button => button.TextContent.Trim())));
        box.Find("#search-suggestion-0").Click();

        AssertChips(box, "Due date: Next week");
        box.WaitForAssertion(() => Assert.Equal(RelativeDay.NextWeek, Address.Where!.Conditions[0].Date!.Kind));
    }

    [Theory]
    [InlineData("en", "start:next", "Start date: Next week")]
    [InlineData("ar", "البدء:next", "تاريخ البدء: الأسبوع القادم")]
    public void Start_values_are_suggested_and_make_a_start_date_chip(string code, string typed, string chip)
    {
        UseLanguage(code);
        IRenderedComponent<SearchBox> box = Render<SearchBox>();

        box.Find("#search-box").Input(typed);
        box.Find("#search-suggestions button").Click();

        AssertChips(box, chip);
        Assert.Equal(FilterField.StartDate, SearchAddress.Read(new Uri(Navigation.Uri).Query).Where!.Conditions[0].Field);
    }

    [Fact]
    public void While_a_name_is_typed_the_matches_are_listed_and_picking_one_makes_the_chip()
    {
        UseLanguage("en");
        Server.Answer<ISearchService, IReadOnlyList<SearchSuggestion>>(service => service.SuggestAsync(default!, default),
            [new SearchSuggestion(MONA, "Mona Al-Saud", "mona@alnoor.example"), new SearchSuggestion(9, "Mona Hadi", "hadi@alnoor.example")]);
        IRenderedComponent<SearchBox> box = Render<SearchBox>();

        box.Find("#search-box").Input("fix assignee:mon");
        _clock.Advance(TimeSpan.FromSeconds(1));

        box.WaitForAssertion(() => Assert.Equal(["Mona Al-Saud", "Mona Hadi"], box.FindAll("#search-suggestions button .font-medium").Select(name => name.TextContent)));
        SearchSuggestForm sent = Assert.Single(Server.Sent<ISearchService, SearchSuggestForm>(service => service.SuggestAsync(default!, default)));
        Assert.Equal((SearchOperator.Assignee, "mon"), (sent.Operator, sent.Text));
        box.WaitForAssertion(() => Assert.Equal("mona@alnoor.example", box.Find("#search-suggestion-0 .text-muted").TextContent));
        box.Find("#search-suggestion-0").Click();

        AssertChips(box, "Assignee: Mona Al-Saud");
        box.WaitForAssertion(() =>
        {
            Assert.Equal("fix", Address.Text);
            Assert.Equal([MONA.ToString()], Address.Where!.Conditions[0].Values);
        });
        box.WaitForAssertion(() => Assert.Empty(box.FindAll("#search-suggestions")));
    }

    [Theory]
    [InlineData("project:", "None")]
    [InlineData("assignee:", "Me", "Nobody")]
    [InlineData("assignee:mon")]
    public void A_suggestion_call_that_fails_leaves_only_the_values_that_need_none_and_says_so(string typed, params string[] left)
    {
        UseLanguage("en");
        Server.Hold<ISearchService, IReadOnlyList<SearchSuggestion>>(service => service.SuggestAsync(default!, default)).SetException(new RemoteServiceException("Down", 500));
        IRenderedComponent<SearchBox> box = Render<SearchBox>();

        box.Find("#search-box").Input(typed);
        _clock.Advance(TimeSpan.FromSeconds(1));

        box.WaitForAssertion(() => Assert.Single(Server.CallsTo<ISearchService>(service => service.SuggestAsync(default!, default))));
        box.WaitForAssertion(() => Assert.Equal(left, box.FindAll("#search-suggestions button").Select(button => button.TextContent.Trim())));
        Assert.NotEmpty(box.Find("[role=status] > #search-failed").TextContent);
        Assert.Empty(box.FindAll("#search-no-match"));
        AssertNamesItsList(box);
        box.Find("#search-box").Input("is:late");
        Assert.Empty(box.FindAll("#search-failed"));
        box.WaitForAssertion(() => Assert.Single(box.FindAll("#search-suggestions button")));
    }

    [Theory]
    [InlineData("en", "fix related:cap", "Related to: Rig the cape")]
    [InlineData("ar", "fix مرتبطة:cap", "مرتبطة بـ: Rig the cape")]
    public void A_related_value_suggests_tasks_and_picking_one_makes_a_Related_to_chip(string code, string typed, string chip)
    {
        UseLanguage(code);
        Server.Answer<ISearchService, IReadOnlyList<SearchSuggestion>>(service => service.SuggestAsync(default!, default), [new SearchSuggestion(7, "Rig the cape")]);
        Server.Answer<ISearchService, SearchNames>(service => service.NameAsync(default!, default), new SearchNames([new SearchName(FilterValueType.Task, 7, "Rig the cape")]));
        IRenderedComponent<SearchBox> box = Render<SearchBox>();

        box.Find("#search-box").Input(typed);
        _clock.Advance(TimeSpan.FromSeconds(1));
        box.WaitForAssertion(() => Assert.Equal(["Rig the cape"], box.FindAll("#search-suggestions button .font-medium").Select(name => name.TextContent)));
        Assert.Equal(SearchOperator.Related, Assert.Single(Server.Sent<ISearchService, SearchSuggestForm>(service => service.SuggestAsync(default!, default))).Operator);
        box.Find("#search-suggestion-0").Click();

        AssertChips(box, chip);
        FilterCondition picked = SearchAddress.Read(new Uri(Navigation.Uri).Query).Where!.Conditions[0];
        Assert.Equal(FilterField.RelatedTo, picked.Field);
        Assert.Equal(["7"], picked.Values);
    }

    [Theory]
    [InlineData("en", "fix form:ban", "Form: Banner request")]
    [InlineData("ar", "fix النموذج:ban", "النموذج: Banner request")]
    public void A_form_value_suggests_forms_and_picking_one_makes_a_Form_chip(string code, string typed, string chip)
    {
        UseLanguage(code);
        Server.Answer<ISearchService, IReadOnlyList<SearchSuggestion>>(service => service.SuggestAsync(default!, default), [new SearchSuggestion(7, "Banner request", "Art")]);
        Server.Answer<ISearchService, SearchNames>(service => service.NameAsync(default!, default), new SearchNames([new SearchName(FilterValueType.Form, 7, "Banner request")]));
        IRenderedComponent<SearchBox> box = Render<SearchBox>();

        box.Find("#search-box").Input(typed);
        _clock.Advance(TimeSpan.FromSeconds(1));
        box.WaitForAssertion(() => Assert.Equal(["Banner request"], box.FindAll("#search-suggestions button .font-medium").Select(name => name.TextContent)));
        Assert.Equal(SearchOperator.Form, Assert.Single(Server.Sent<ISearchService, SearchSuggestForm>(service => service.SuggestAsync(default!, default))).Operator);
        box.Find("#search-suggestion-0").Click();

        AssertChips(box, chip);
        FilterCondition picked = Assert.Single(Address.Where!.Conditions);
        Assert.Equal(FilterField.Form, picked.Field);
        Assert.Equal(["7"], picked.Values);
    }

    [Theory]
    [InlineData("en", "Form: Private")]
    [InlineData("ar", "النموذج: خاص")]
    public void A_form_the_reader_may_not_see_is_a_private_chip(string code, string chip)
    {
        UseLanguage(code);
        Server.Answer<ISearchService, SearchNames>(service => service.NameAsync(default!, default), new SearchNames([new SearchName(FilterValueType.Form, 7, null)]));
        Navigation.NavigateTo(SearchAddress.Write(new SearchQuery(string.Empty, new FilterGroup { Conditions = [new FilterCondition { Field = FilterField.Form, Operator = FilterOperator.Is, Values = ["7"] }] })));

        IRenderedComponent<SearchBox> box = Render<SearchBox>();

        AssertChips(box, chip);
    }

    [Fact]
    public void The_arrow_keys_and_enter_pick_a_suggestion()
    {
        UseLanguage("en");
        IRenderedComponent<SearchBox> box = Render<SearchBox>();

        box.Find("#search-box").Input("is:");
        box.WaitForElement("#search-suggestion-1");
        box.Find("div.relative").KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        box.Find("div.relative").KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        box.Find("form").Submit();

        AssertChips(box, "Status: Done");
        box.WaitForAssertion(() => Assert.Equal(["Done", "Approved"], Address.Where!.Conditions[0].Values));
    }

    [Theory]
    [InlineData("en", "Nothing matches “zzz”. It is searched as words.", "“assignee:zzz” was searched as words. Pick a match from the list to filter by it.")]
    [InlineData("ar", "لا شيء يطابق «zzz». سيُبحث عنه ككلمات.", "بُحث عن «assignee:zzz» ككلمات. اختر نتيجة من القائمة لتصفية بها.")]
    public void A_value_never_picked_stays_in_the_words_with_a_hint(string code, string noMatch, string searchedAsWords)
    {
        UseLanguage(code);
        Server.Answer<ISearchService, IReadOnlyList<SearchSuggestion>>(service => service.SuggestAsync(default!, default), []);
        IRenderedComponent<SearchBox> box = Render<SearchBox>();

        box.Find("#search-box").Input("assignee:zzz");
        _clock.Advance(TimeSpan.FromSeconds(1));

        box.WaitForAssertion(() => Assert.Equal(noMatch, box.Find("#search-no-match").TextContent));
        AssertNamesItsList(box);
        box.Find("form").Submit();
        box.WaitForAssertion(() => Assert.Equal(("assignee:zzz", null), (Address.Text, Address.Where)));
        IRenderedComponent<SearchPage> page = Render<SearchPage>();
        page.WaitForAssertion(() => Assert.Equal(searchedAsWords, page.Find(".search-operator-hint").TextContent));
    }

    [Theory]
    [InlineData("en", "/projects/5", "Results in project: Spring release", "In project: Spring release", "project:5")]
    [InlineData("en", "/teams/3", "Results in team: Art", "In team: Art", "team:3")]
    [InlineData("en", "/teams/3/intake", "Results in Intake: Art", "In Intake: Art", "intake:3")]
    [InlineData("ar", "/projects/5", "النتائج في المشروع: Spring release", "في المشروع: Spring release", "project:5")]
    [InlineData("ar", "/teams/3", "النتائج في الفريق: Art", "في الفريق: Art", "team:3")]
    [InlineData("ar", "/teams/3/intake", "النتائج في طلبات الفريق: Art", "في طلبات الفريق: Art", "intake:3")]
    public async Task The_results_in_the_project_team_or_Intake_open_are_listed_last_and_the_search_then_shows_its_chip(string code, string path, string results, string chip, string scope)
    {
        UseLanguage(code);
        Navigation.NavigateTo(path);
        IRenderedComponent<SearchBox> box = RenderSignedIn<SearchBox>(DefaultServerAnswers.ADMIN);
        Assert.Empty(Server.CallsTo<ISearchService>(service => service.NameAsync(default!, default)));
        await TypeAsync(box, "rig");
        Assert.Empty(box.FindAll(".search-chip"));

        Assert.Equal(results, box.Find("#palette-search-place .palette-name").TextContent);
        await box.Find("#palette-search-place").ClickAsync();

        Assert.Equal(new SearchQuery("rig", Scope: SearchScope.Read(scope)), Address with { Kind = null });
        box.WaitForAssertion(() => Assert.Equal(chip, box.Find("#search-chip-scope").TextContent));
    }

    [Theory]
    [InlineData("rig", "rig")]
    [InlineData("rig assignee:me", "rig")]
    public async Task Control_Enter_in_a_project_searches_everywhere(string typed, string words)
    {
        Navigation.NavigateTo("/projects/5");
        IRenderedComponent<SearchBox> box = RenderSignedIn<SearchBox>(DefaultServerAnswers.ADMIN);
        Task typing = box.Find("#search-box").InputAsync(typed);

        await box.Find("#search-box").KeyDownAsync(new KeyboardEventArgs { Key = KeyNames.ENTER, CtrlKey = true });
        await typing;

        Assert.Equal((words, null), (Address.Text, Address.Scope));
        Assert.Equal(typed != words, Address.Where is not null);
    }

    [Fact]
    public async Task An_operator_typed_in_a_project_searches_there_once_typing_pauses_and_the_list_closes()
    {
        Navigation.NavigateTo("/projects/5");
        IRenderedComponent<SearchBox> box = RenderSignedIn<SearchBox>(DefaultServerAnswers.ADMIN);

        await TypeAsync(box, "assignee:me rig");

        Assert.Equal(("rig", "project:5"), (Address.Text, Address.Scope!.Write()));
        Assert.Equal(FilterField.Assignee, Assert.Single(Address.Where!.Conditions).Field);
        Assert.Empty(box.FindAll("#command-palette"));
        Assert.Equal("rig", box.Find("#search-box").GetAttribute("value"));
    }

    [Fact]
    public async Task Words_typed_while_the_box_settles_are_kept_and_searched_themselves()
    {
        IRenderedComponent<SearchBox> box = RenderSignedIn<SearchBox>(DefaultServerAnswers.ADMIN);
        TaskCompletionSource settling = new();
        Box.Settling = settling.Task;
        Task first = box.Find("#search-box").InputAsync("assignee:me rig");
        _clock.Advance(TimeSpan.FromSeconds(1));
        box.WaitForAssertion(() => Assert.Equal(1, Box.Settled));
        Task second = box.Find("#search-box").InputAsync("assignee:me rigging");

        settling.SetResult();
        await first;
        Assert.Equal("assignee:me rigging", box.Find("#search-box").GetAttribute("value"));
        _clock.Advance(TimeSpan.FromSeconds(1));
        await second;

        Assert.Equal("rigging", Address.Text);
    }

    [Fact]
    public async Task Suggested_values_are_read_out_as_options_of_the_box_in_place_of_what_the_words_find()
    {
        IRenderedComponent<SearchBox> box = RenderSignedIn<SearchBox>(DefaultServerAnswers.ADMIN);
        Task typing = box.Find("#search-box").InputAsync("rig is:");
        await box.Find("#search-box").KeyDownAsync(new KeyboardEventArgs { Key = KeyNames.ARROW_DOWN });

        Assert.Equal("search-suggestion-list", box.Find("#search-box").GetAttribute("aria-controls"));
        Assert.Equal("search-suggestion-0", box.Find("#search-box").GetAttribute("aria-activedescendant"));
        Assert.Equal("search-suggestion-0", box.Find("#search-suggestion-list [role=option][aria-selected=true]").Id);
        Assert.Empty(box.FindAll("#command-palette"));
        _clock.Advance(TimeSpan.FromSeconds(1));
        await typing;
    }

    [Theory]
    [InlineData("en", "Loading…", "All results for “project:spr”", "Couldn't read everything just now, so something may be missing here.")]
    [InlineData("ar", "جارٍ التحميل…", "كل النتائج عن «project:spr»", "تعذّرت قراءة كل شيء الآن، وقد تكون القائمة ناقصة.")]
    public async Task Values_looked_up_are_said_to_be_awaited_then_missing_after_ten_seconds_with_all_the_results_in_reach(string code, string awaited, string results, string failed)
    {
        UseLanguage(code);
        Server.Hold<ISearchService, IReadOnlyList<SearchSuggestion>>(service => service.SuggestAsync(default!, default));
        IRenderedComponent<SearchBox> box = RenderSignedIn<SearchBox>(DefaultServerAnswers.ADMIN);

        Task typing = TypeAsync(box, "project:spr");
        box.WaitForAssertion(() => Assert.Equal(awaited, box.Find("#search-suggestions [role=status]").TextContent));
        Assert.Equal(results, box.Find("#search-suggestion-list [role=option] .palette-name").TextContent);
        await box.Find("#search-box").KeyDownAsync(new KeyboardEventArgs { Key = KeyNames.ARROW_DOWN });
        Assert.Equal("palette-search", box.Find("#search-box").GetAttribute("aria-activedescendant"));
        AssertNamesItsList(box);
        box.WaitForAssertion(() => Assert.Single(Server.CallsTo<ISearchService>(service => service.SuggestAsync(default!, default))));
        _clock.Advance(TimeSpan.FromSeconds(10));
        await typing;

        Assert.Equal(failed, box.Find("#search-suggestions [role=status]").TextContent);
        Assert.Equal("palette-search", box.Find("#search-box").GetAttribute("aria-activedescendant"));
        AssertFitsAPhone(box);
        await box.Find("form").SubmitAsync();
        Assert.Equal("project:spr", Address.Text);
    }

    [Fact]
    public async Task An_answer_for_a_value_typed_over_is_dropped()
    {
        UseLanguage("en");
        TaskCompletionSource<IReadOnlyList<SearchSuggestion>> first = Server.Hold<ISearchService, IReadOnlyList<SearchSuggestion>>(service => service.SuggestAsync(default!, default));
        IRenderedComponent<SearchBox> box = RenderSignedIn<SearchBox>(DefaultServerAnswers.ADMIN);
        Task typing = TypeAsync(box, "project:spr");
        box.WaitForAssertion(() => Assert.Single(Server.CallsTo<ISearchService>(service => service.SuggestAsync(default!, default))));

        Task typingOn = box.Find("#search-box").InputAsync("project:sum");
        first.SetResult([new SearchSuggestion(SPRING, "Spring release")]);
        await typing;

        Assert.Empty(box.FindAll("#search-suggestion-0"));
        Assert.NotEmpty(box.FindAll("#search-awaited"));
        await box.Find("#search-box").KeyDownAsync(new KeyboardEventArgs { Key = KeyNames.ESCAPE });
        await typingOn;
    }

    [Fact]
    public async Task A_place_chip_says_the_new_name_once_its_project_is_renamed()
    {
        UseLanguage("en");
        Navigation.NavigateTo("/search?q=rig&scope=project%3A5");
        IRenderedComponent<SearchBox> box = Render<SearchBox>();
        box.WaitForAssertion(() => Assert.Equal("In project: Spring release", box.Find("#search-chip-scope").TextContent));
        Server.Answer<ISearchService, SearchNames>(service => service.NameAsync(default!, default), new SearchNames([new SearchName(FilterValueType.Project, SPRING, "Summer release")]));

        await box.InvokeAsync(() => _feed.RaiseAsync(LiveItem.ProjectList));

        box.WaitForAssertion(() => Assert.Equal("In project: Summer release", box.Find("#search-chip-scope").TextContent));
    }

    [Fact]
    public void Taking_a_chip_off_a_search_changes_it_in_place_and_the_words_stay()
    {
        UseLanguage("en");
        FilterGroup filter = new() { Conditions = [TypedConditions.Tasks.ConditionOf(SearchOperator.Assignee, MONA), TypedConditions.Tasks.ConditionOf(SearchOperator.Project, SPRING)] };
        Navigation.NavigateTo(SearchAddress.Write(new SearchQuery("rig", filter, SearchScope.Read("team:3"))));
        IRenderedComponent<SearchPage> page = Render<SearchPage>();
        page.WaitForAssertion(() => Assert.Equal(["Assignee: Mona Al-Saud", "Project: Spring release"], page.FindAll(".filter-chip-open").Select(chip => chip.TextContent.Trim())));

        page.Find("#filter-chip-0-remove").Click();

        page.WaitForAssertion(() => Assert.Equal(("rig", FilterField.Project, "team:3"), (Address.Text, Assert.Single(Address.Where!.Conditions).Field, Address.Scope!.Write())));
        Assert.True(Navigation.History.First().Options.ReplaceHistoryEntry);
    }

    [Theory]
    [InlineData("en", "Project: Private")]
    [InlineData("ar", "المشروع: خاص")]
    public void A_project_the_opener_may_not_read_shows_as_a_private_chip(string code, string chip)
    {
        UseLanguage(code);
        FilterGroup filter = new() { Conditions = [TypedConditions.Tasks.ConditionOf(SearchOperator.Project, 99)] };
        Navigation.NavigateTo(SearchAddress.Write(new SearchQuery("rig", filter)));

        IRenderedComponent<SearchBox> box = Render<SearchBox>();

        AssertChips(box, chip);
    }

    [Fact]
    public void A_filter_of_groups_is_one_chip_that_clears_it()
    {
        UseLanguage("en");
        FilterGroup filter = new() { Groups = [new FilterGroup { Conditions = [TypedConditions.Tasks.ConditionOf(SearchOperator.Tag, 1), TypedConditions.Tasks.ConditionOf(SearchOperator.Tag, 2)] }] };
        Navigation.NavigateTo(SearchAddress.Write(new SearchQuery("rig", filter)));
        IRenderedComponent<SearchPage> page = Render<SearchPage>();

        Assert.Equal("Advanced filter (2)", page.Find("#filter-chip-group-0-button").TextContent.Trim());
        page.Find("#filter-chip-group-0-remove").Click();

        page.WaitForAssertion(() => Assert.Null(Address.Where));
    }

    [Fact]
    public void A_search_page_with_a_scope_asks_for_the_scope_and_lists_tasks_only()
    {
        UseLanguage("en");
        Navigation.NavigateTo(SearchAddress.Write(new SearchQuery("rig", Scope: SearchScope.Read("project:5"))));

        IRenderedComponent<SearchPage> page = Render<SearchPage>();

        page.WaitForAssertion(() => Assert.Equal("Nothing matches “rig”.", page.Find("#search-empty").TextContent.Trim()));
        SearchForm form = Assert.Single(Server.Sent<ISearchService, SearchForm>(service => service.SearchAsync(default!, default)));
        Assert.Equal(("rig", "project:5"), (form.Text, form.Scope!.Write()));
        Assert.Empty(page.FindAll("#search-all-results"));
    }

    [Fact]
    public void A_scope_alone_lists_the_places_tasks_and_has_a_link()
    {
        UseLanguage("en");
        Navigation.NavigateTo(SearchAddress.Write(new SearchQuery(string.Empty, Scope: SearchScope.Read("team:3"))));

        IRenderedComponent<SearchPage> page = Render<SearchPage>();

        page.WaitForElement("#search-copy-link");
        SearchForm form = Assert.Single(Server.Sent<ISearchService, SearchForm>(service => service.SearchAsync(default!, default)));
        Assert.Equal(("", "team:3"), (form.Text, form.Scope!.Write()));
        Assert.Empty(page.FindAll("#search-operators-hint"));
    }

    [Fact]
    public void Typed_operators_in_a_link_become_chips_and_a_filter()
    {
        UseLanguage("en");
        Navigation.NavigateTo(SearchAddress.Write(new SearchQuery("assignee:me is:open rig")));

        IRenderedComponent<SearchPage> page = Render<SearchPage>();

        page.WaitForAssertion(() =>
        {
            SearchForm form = Assert.Single(Server.Sent<ISearchService, SearchForm>(service => service.SearchAsync(default!, default)));
            Assert.Equal(("rig", 2), (form.Text, form.Where!.Conditions.Count));
        });
    }

    [Fact]
    public void Each_value_never_picked_has_its_own_hint()
    {
        UseLanguage("en");
        Navigation.NavigateTo(SearchAddress.Write(new SearchQuery("assignee:zzz project:yyy")));

        IRenderedComponent<SearchPage> page = Render<SearchPage>();

        page.WaitForAssertion(() => Assert.Equal(2, page.FindAll(".search-operator-hint").Count));
    }

    [Theory]
    [InlineData("en", "Copy link", "Copied")]
    [InlineData("ar", "نسخ الرابط", "نُسخ")]
    public void Copy_link_puts_a_link_that_reopens_the_search_exactly_on_the_clipboard(string code, string copy, string copied)
    {
        UseLanguage(code);
        StubBrowserClipboard clipboard = new();
        Services.AddSingleton<IBrowserClipboard>(clipboard);
        FilterGroup filter = new() { Conditions = [TypedConditions.Tasks.ConditionOf(SearchOperator.Assignee, MONA), TypedConditions.Tasks.ConditionOf(SearchOperator.Is, "done")!] };
        SearchQuery search = new("rig & cape", filter, SearchScope.Read("intake:3"), SearchKind.Task);
        Navigation.NavigateTo(SearchAddress.Write(search));
        IRenderedComponent<SearchPage> page = Render<SearchPage>();

        page.WaitForAssertion(() => Assert.Equal(copy, page.Find("#search-copy-link").TextContent.Trim()));
        page.Find("#search-copy-link").Click();

        string link = Assert.Single(clipboard.Copied);
        Assert.StartsWith("http://localhost/search?", link);
        SearchQuery reopened = SearchAddress.Read(new Uri(link).Query);
        Assert.Equal(("rig & cape", SearchKind.Task, "intake:3"), (reopened.Text, reopened.Kind, reopened.Scope!.Write()));
        Assert.Equal(FilterAddress.Write(filter), FilterAddress.Write(reopened.Where));
        page.WaitForAssertion(() => Assert.Equal(copied, page.Find("#search-copy-link").TextContent.Trim()));
    }

    [Fact]
    public void The_quick_filters_keep_the_scope()
    {
        UseLanguage("en");
        Navigation.NavigateTo(SearchAddress.Write(new SearchQuery("rig", Scope: SearchScope.Read("project:5"))));

        IRenderedComponent<SearchPage> page = Render<SearchPage>();

        page.Find("#quick-Late").Click();

        page.WaitForAssertion(() => Assert.Equal((FilterField.Late, "project:5"), (Assert.Single(Address.Where!.Conditions).Field, Address.Scope!.Write())));
    }

    [Fact]
    public void The_box_with_chips_fits_a_phone()
    {
        UseLanguage("en");
        Navigation.NavigateTo("/search?q=rig&scope=project%3A5");

        IRenderedComponent<SearchBox> box = Render<SearchBox>();

        box.WaitForElement("#search-chip-scope");
        AssertFitsAPhone(box);
    }

    /// <summary>Checks the chips the page shows for the filter the box put in the address.</summary>
    private void AssertChips(IRenderedComponent<SearchBox> box, params string[] expected)
    {
        box.WaitForAssertion(() => Assert.NotNull(Address.Where));
        IRenderedComponent<FilterChips> chips = Render<FilterChips>(parameters => parameters.Add(component => component.Text, FilterAddress.Write(Address.Where)));
        chips.WaitForAssertion(() => Assert.Equal(expected, chips.FindAll(".filter-chip-open").Select(chip => chip.TextContent.Trim())));
    }

    /// <summary>Checks that the box names a list as open only while it is drawn.</summary>
    private static void AssertNamesItsList(IRenderedComponent<SearchBox> box)
    {
        string? list = box.Find("#search-box").GetAttribute("aria-controls");
        Assert.Equal(box.FindAll("[role=listbox]").SingleOrDefault()?.Id, list);
        Assert.Equal(list is null ? "false" : "true", box.Find("#search-box").GetAttribute("aria-expanded"));
    }

    private async Task TypeAsync(IRenderedComponent<SearchBox> box, string text)
    {
        Task typing = box.Find("#search-box").InputAsync(text);
        _clock.Advance(TimeSpan.FromSeconds(1));
        await typing;
    }
}
