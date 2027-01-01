using System.Globalization;
using Bunit;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace Hasana.Server.Client.Tests;

public sealed class PropertyPickerTests : LocalisedContextBase
{
    private static readonly string[] PEOPLE = ["Sara Nasser", "Huda Karim", "Omar Salem"];

    private static readonly string[] FIRST_NAMES =
    [
        "أحمد", "احمد", "أَحْمَد", "إيمان", "آمنة", "فاطمة", "فاطمه", "مُنى", "منى", "عليّ", "على", "سـارة", "ﻋﻠﻲ", "José", "Jose\u0301", "jose", "ZOË", "Straße",
        "STRASSE", "Ægir", "Łukasz", "Işıl", "Ilker", "O’Brien", "O'Brien", "Ｓａｒａ", "Sa\u200Dra", "Ng", "Đặng", "李雷",
    ];

    private static readonly string[] LAST_NAMES = ["الهادي", "عبد الله", "عبدالله", "Núñez", "Nunez", "van der Berg", "Al-Saud", "Åberg 2", "(you)", "٣"];

    private static readonly string[] TEAMS = ["Design", "الإنتاج", "Équipe", "R&D 3"];

    private static readonly string[] SEARCHES =
    [
        "a", "احمد", "أحمد", "اح", "ايمان", "ة", "ه", "ى", "ي", "ّ", "سارة", "علي", "jose", "JOSÉ", "e\u0301", "zoe", "ss", "ß", "ae", "l", "i", "İ", "ı", "o'", "’", "sara", "ng", "n", "d",
        "da", "雷", "nunez", "الله", "عبد ا", "al-", "-", " ", "aberg 2", "(", "3", "٣", "انتاج", "equipe", "r&d", "\u200D", "ـ", "zz",
    ];

    private readonly StubBrowserElements _elements = new();
    private string? _picked;

    public PropertyPickerTests() => Services.AddSingleton<IBrowserElements>(_elements);

    [Fact]
    public void A_list_that_closed_before_focus_reached_it_breaks_nothing()
    {
        JSInterop.SetupVoid("Blazor._internal.domWrapper.focus", _ => true).SetException(new JSException("Unable to focus an invalid element."));

        IRenderedComponent<PropertyPicker<string>> picker = Open(isSearched: true);
        picker.Find("#person").Click();

        Assert.Empty(picker.FindAll("#person-options"));
    }

    [Fact]
    public void Typing_narrows_the_options_by_their_words_and_their_group_and_Enter_picks_the_first()
    {
        UseLanguage("en");
        IRenderedComponent<PropertyPicker<string>> picker = Open(isSearched: true);
        Assert.Equal(["Art", "Design"], picker.FindAll(".picker-group").Select(group => group.TextContent));

        picker.Find("#person-search").Input("design");
        Assert.Equal(["Omar Salem"], Offered(picker));
        picker.Find("#person-search").Input("hUDa");
        Assert.Equal(["Huda Karim"], Offered(picker));
        picker.Find("#person-search").KeyDown(new KeyboardEventArgs { Key = "Enter" });

        Assert.Equal("Huda Karim", _picked);
        Assert.Empty(picker.FindAll("#person-options"));
    }

    [Theory]
    [InlineData("en", "Nothing matches “zz”.")]
    [InlineData("ar", "لا شيء يطابق «zz».")]
    public void A_search_that_finds_nobody_says_so_and_Enter_picks_nothing(string code, string none)
    {
        UseLanguage(code);
        IRenderedComponent<PropertyPicker<string>> picker = Open(isSearched: true);

        picker.Find("#person-search").Input("zz");
        picker.Find("#person-search").KeyDown(new KeyboardEventArgs { Key = "Enter" });

        Assert.Equal(none, picker.Find("#person-none").TextContent);
        Assert.Null(_picked);
        AssertFitsAPhone(picker);
    }

    [Fact]
    public void Escape_closes_the_options_and_picks_nothing()
    {
        UseLanguage("en");
        IRenderedComponent<PropertyPicker<string>> picker = Open(isSearched: false);
        Assert.Empty(picker.FindAll("#person-search"));

        picker.Find("#person-options").KeyDown(new KeyboardEventArgs { Key = "Escape" });

        Assert.Empty(picker.FindAll("#person-options"));
        Assert.Equal("false", picker.Find("#person").GetAttribute("aria-expanded"));
        Assert.Null(_picked);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_picker_whose_page_is_left_as_it_opens_raises_nothing(bool isSearched)
    {
        JSInterop.SetupVoid("Blazor._internal.domWrapper.focus", _ => true).SetException(new JSException("Unable to focus an invalid element."));
        HeldKeyboard keyboard = new();
        Services.AddSingleton<IBrowserKeyboard>(keyboard);
        Task<Exception> raised = Renderer.UnhandledException;
        Open(isSearched);

        await DisposeComponentsAsync();
        await Renderer.Dispatcher.InvokeAsync(keyboard.Held.SetResult);

        Assert.False(raised.IsCompleted, raised.IsCompleted ? (await raised).ToString() : null);
    }

    [Fact]
    public void Enter_in_the_search_box_does_not_also_click_the_button_that_gets_focus_back()
    {
        UseLanguage("en");
        BunitJSModuleInterop keyboard = JSInterop.SetupModule("./js/keyboard.js");
        IRenderedComponent<PropertyPicker<string>> picker = Open(isSearched: true);

        JSRuntimeInvocation call = keyboard.VerifyInvoke("preventKeyDefaults", 2)[1];

        Assert.Equal(picker.Find("#person-search").GetAttribute("blazor:elementReference"), Assert.IsType<ElementReference>(call.Arguments[0]).Id);
        Assert.Equal(["Enter"], Assert.IsAssignableFrom<IEnumerable<string>>(call.Arguments[1]));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_search_finds_what_comparing_each_name_and_team_by_itself_finds_in_the_same_order(string code)
    {
        UseLanguage(code);
        List<string> names = FIRST_NAMES.SelectMany(first => LAST_NAMES.Select(last => $"{first} {last}")).ToList();
        IRenderedComponent<PropertyPicker<int>> picker = OpenLong(names.Count * 2, index => names[index % names.Count]);
        picker.Render(parameters => parameters.Add(shown => shown.GroupText, index => TEAMS[index % 7 % TEAMS.Length]));

        foreach (string search in SEARCHES)
        {
            picker.Find("#person-search").Input(search);
            List<string> expected = Enumerable.Range(0, names.Count * 2)
                .Where(index => search.Trim().Length == 0 || Holds(names[index % names.Count], search) || Holds(TEAMS[index % 7 % TEAMS.Length], search))
                .Select(index => $"person-option-{index}")
                .ToList();

            Assert.Equal(expected.Take(50), OptionIds(picker));
            Assert.Equal(Math.Max(0, expected.Count - 50) > 0, picker.FindAll("#person-more").Count > 0);
            Assert.All(picker.FindAll("[role=option]"), option => Assert.Equal(expected.Count.ToString(CultureInfo.InvariantCulture), option.GetAttribute("aria-setsize")));
            while (picker.FindAll("#person-more").Count > 0)
                picker.Find("#person-more").Click();

            Assert.Equal(expected, OptionIds(picker));
        }
    }

    [Theory]
    [InlineData("en", "Show 1,394 more", "Show 1 more")]
    [InlineData("ar", "عرض 1,394 خيارًا آخر", "عرض خيار آخر")]
    public void A_long_list_draws_its_first_options_and_says_how_many_more_there_are(string code, string many, string one)
    {
        UseLanguage(code);
        IRenderedComponent<PropertyPicker<int>> picker = OpenLong(1444, index => $"Person {index}");

        Assert.Equal(50, picker.FindAll(".picker-option").Count);
        Assert.Equal(many, picker.Find("#person-more").TextContent.Trim());
        Assert.Equal(("50", "1444"), (picker.FindAll("[role=option]")[49].GetAttribute("aria-posinset"), picker.FindAll("[role=option]")[49].GetAttribute("aria-setsize")));
        AssertFitsAPhone(picker);

        picker.Render(parameters => parameters.Add(shown => shown.Items, Enumerable.Range(0, 51).ToList()));
        Assert.Equal(one, picker.Find("#person-more").TextContent.Trim());
        picker.Render(parameters => parameters.Add(shown => shown.Items, Enumerable.Range(0, 50).ToList()));
        Assert.Empty(picker.FindAll("#person-more"));
    }

    [Fact]
    public async Task Scrolling_and_the_arrow_keys_reach_the_options_beyond_those_drawn()
    {
        IRenderedComponent<PropertyPicker<int>> picker = OpenLong(120, index => $"Person {index}");

        await _elements.Neared["person-menu"]();
        Assert.Equal(100, picker.FindAll(".picker-option").Count);
        for (int press = 0; press <= 100; press++)
            await picker.Find("#person-search").KeyDownAsync(new KeyboardEventArgs { Key = "ArrowDown" });

        Assert.Equal(120, picker.FindAll(".picker-option").Count);
        Assert.Empty(picker.FindAll("#person-more"));
        Assert.Equal("person-option-100", _elements.Focused[^1]);

        await picker.Find("#person-search").InputAsync("person 1");
        Assert.Equal(31, picker.FindAll(".picker-option").Count);
        await picker.Find("#person-search").InputAsync("person");
        Assert.Equal(50, picker.FindAll(".picker-option").Count);
    }

    [Fact]
    public void Pressing_the_button_for_more_goes_on_from_the_first_new_option_and_Enter_on_it_picks_nobody()
    {
        IRenderedComponent<PropertyPicker<int>> picker = OpenLong(120, index => $"Person {index}");
        picker.Find("#person-search").Input("person");

        picker.Find("#person-more").Focus();
        picker.Find("#person-more").KeyDown(new KeyboardEventArgs { Key = "Enter" });
        Assert.Null(_picked);
        picker.Find("#person-more").Click();

        Assert.Equal(100, picker.FindAll(".picker-option").Count);
        Assert.Equal("person-option-50", _elements.Focused[^1]);
    }

    [Fact]
    public void A_list_without_a_search_box_opens_at_the_option_picked_beyond_those_drawn_at_first()
    {
        IRenderedComponent<PropertyPicker<int>> picker = Render<PropertyPicker<int>>(parameters => parameters
            .Add(shown => shown.Id, "person")
            .Add(shown => shown.Label, "Assignee")
            .Add(shown => shown.Items, Enumerable.Range(0, 200).ToList())
            .Add(shown => shown.Value, 130));

        picker.Find("#person").Click();

        Assert.Equal(150, picker.FindAll(".picker-option").Count);
        Assert.Equal("person-option-130", _elements.Focused[^1]);
    }

    [Fact]
    public void An_open_list_marks_the_option_picked_when_it_stands_past_the_first_ones_and_still_opens_at_its_search_box()
    {
        IRenderedComponent<PropertyPicker<int>> picker = OpenLong(1444, index => $"Person {index}");
        Assert.Equal("person-search", _elements.Focused[^1]);

        picker.Render(parameters => parameters.Add(shown => shown.Value, 130));

        Assert.Equal("person-option-130", picker.Find("[role=option][aria-selected=true] button").Id);
        Assert.Equal(150, picker.FindAll(".picker-option").Count);

        picker.Find("#person-search").Input("person");
        Assert.Equal(50, picker.FindAll(".picker-option").Count);
        picker.Find("#person-search").Input(string.Empty);
        Assert.Single(picker.FindAll("[role=option][aria-selected=true]"));
    }

    [Fact]
    public void An_option_past_the_first_ones_is_picked_from_the_long_list()
    {
        IRenderedComponent<PropertyPicker<int>> picker = OpenLong(120, index => $"Person {index}");
        picker.Find("#person-more").Click();

        picker.Find("#person-option-77").Click();

        Assert.Equal("77", _picked);
        Assert.Empty(picker.FindAll("#person-options"));
    }

    [Fact]
    public void A_key_typed_reads_each_option_at_most_once_and_then_only_those_drawn()
    {
        List<int> reads = [];
        IRenderedComponent<PropertyPicker<int>> picker = OpenLong(1444, index =>
        {
            reads.Add(index);
            return $"Person {index}";
        });
        Assert.InRange(reads.Count, 1, 200);

        picker.Find("#person-search").Input("p");
        reads.Clear();
        picker.Find("#person-search").Input("pe");

        Assert.InRange(reads.Count, 1, 100);
    }

    [Fact]
    public void Where_several_may_be_picked_the_list_stays_open_and_a_new_name_can_be_made()
    {
        UseLanguage("en");
        List<string> picked = ["Sara Nasser"];
        string? made = null;
        IRenderedComponent<PropertyPicker<string>> picker = Render<PropertyPicker<string>>(parameters => parameters
            .Add(shown => shown.Id, "person")
            .Add(shown => shown.Label, "People")
            .Add(shown => shown.Items, PEOPLE)
            .Add(shown => shown.ItemText, person => person)
            .Add(shown => shown.SearchLabel, "Find a person")
            .Add(shown => shown.IsPicked, picked.Contains)
            .Add(shown => shown.ValueChanged, picked.Add)
            .Add(shown => shown.NewText, name => $"Add {name}")
            .Add(shown => shown.OnNew, name => made = name));
        picker.Find("#person").Click();

        picker.Find("#person-search").Input("huda");
        picker.Find("#person-search").KeyDown("Enter");
        Assert.Equal(["Sara Nasser", "Huda Karim"], picked);
        Assert.Equal(PEOPLE, Offered(picker));
        Assert.Equal(["Sara Nasser", "Huda Karim"], picker.FindAll("[aria-selected=true]").Select(option => option.TextContent.Trim()));

        picker.Find("#person-search").Input("huda karim");
        Assert.Empty(picker.FindAll("#person-new"));
        picker.Find("#person-search").Input("Mona");
        Assert.Equal("Add Mona", picker.Find("#person-new").TextContent.Trim());
        picker.Find("#person-search").KeyDown("Enter");

        Assert.Equal("Mona", made);
        Assert.NotEmpty(picker.FindAll("#person-options"));
    }

    [Fact]
    public void Enter_picks_the_first_match_once_the_options_for_the_words_searched_for_are_read()
    {
        UseLanguage("en");
        List<string> asked = [];
        IRenderedComponent<PropertyPicker<string>> picker = Render<PropertyPicker<string>>(parameters => parameters
            .Add(shown => shown.Id, "person")
            .Add(shown => shown.Label, "Task")
            .Add(shown => shown.Items, PEOPLE)
            .Add(shown => shown.ItemText, person => person)
            .Add(shown => shown.SearchLabel, "Search")
            .Add(shown => shown.OnSearch, asked.Add)
            .Add(shown => shown.IsReading, true)
            .Add(shown => shown.ValueChanged, person => _picked = person));
        picker.Find("#person").Click();
        picker.Find("#person-search").Input("omar");

        picker.Find("#person-search").KeyDown("Enter");
        Assert.Null(_picked);

        picker.Render(parameters => parameters.Add(shown => shown.IsReading, false).Add(shown => shown.Items, ["Omar Salem"]));
        picker.WaitForAssertion(() => Assert.Equal("Omar Salem", _picked));
        Assert.Equal([string.Empty, "omar"], asked);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_Enter_still_waiting_for_options_picks_nothing_once_the_words_change_or_the_list_closes(bool isTypingOn)
    {
        UseLanguage("en");
        IRenderedComponent<PropertyPicker<string>> picker = Render<PropertyPicker<string>>(parameters => parameters
            .Add(shown => shown.Id, "person")
            .Add(shown => shown.Label, "Person")
            .Add(shown => shown.Items, PEOPLE)
            .Add(shown => shown.ItemText, person => person)
            .Add(shown => shown.SearchLabel, "Search")
            .Add(shown => shown.IsReading, true)
            .Add(shown => shown.ValueChanged, person => _picked = person));
        picker.Find("#person").Click();
        picker.Find("#person-search").Input("omar");
        picker.Find("#person-search").KeyDown("Enter");

        if (isTypingOn)
            picker.Find("#person-search").Input("huda");
        else
            picker.Find("#person").Click();
        picker.Render(parameters => parameters.Add(shown => shown.IsReading, false));

        Assert.Null(_picked);
    }

    /// <summary>Whether <paramref name="text" /> holds <paramref name="search" /> in any case and with or without marks over letters.</summary>
    private static bool Holds(string text, string search) =>
        CultureInfo.CurrentCulture.CompareInfo.IndexOf(text, search.Trim(), CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;

    private static IEnumerable<string?> OptionIds(IRenderedComponent<PropertyPicker<int>> picker) => picker.FindAll(".picker-option").Select(option => option.Id);

    /// <summary>Opens a searched list of the numbers below <paramref name="count" />.</summary>
    private IRenderedComponent<PropertyPicker<int>> OpenLong(int count, Func<int, string> textOf)
    {
        IRenderedComponent<PropertyPicker<int>> picker = Render<PropertyPicker<int>>(parameters => parameters
            .Add(shown => shown.Id, "person")
            .Add(shown => shown.Label, "Assignee")
            .Add(shown => shown.Items, Enumerable.Range(0, count).ToList())
            .Add(shown => shown.ItemText, textOf)
            .Add(shown => shown.SearchLabel, "Find a person")
            .Add(shown => shown.Value, 0)
            .Add(shown => shown.ValueChanged, person => _picked = person.ToString(CultureInfo.InvariantCulture)));
        picker.Find("#person").Click();
        return picker;
    }

    private static IEnumerable<string> Offered(IRenderedComponent<PropertyPicker<string>> picker) => picker.FindAll(".picker-option").Select(option => option.TextContent.Trim());

    private IRenderedComponent<PropertyPicker<string>> Open(bool isSearched)
    {
        IRenderedComponent<PropertyPicker<string>> picker = Render<PropertyPicker<string>>(parameters => parameters
            .Add(shown => shown.Id, "person")
            .Add(shown => shown.Label, "Assignee")
            .Add(shown => shown.Items, PEOPLE)
            .Add(shown => shown.ItemText, person => person)
            .Add(shown => shown.GroupText, person => person == "Omar Salem" ? "Design" : "Art")
            .Add(shown => shown.SearchLabel, isSearched ? "Find a person" : null)
            .Add(shown => shown.Value, "Sara Nasser")
            .Add(shown => shown.ValueChanged, person => _picked = person));
        picker.Find("#person").Click();
        return picker;
    }

    /// <summary>An <see cref="IBrowserKeyboard" /> that adds its listeners once <see cref="Held" /> completes.</summary>
    private sealed class HeldKeyboard : IBrowserKeyboard
    {
        public TaskCompletionSource Held { get; } = new();

        public async Task<IAsyncDisposable> PreventDefaultsAsync(ElementReference element, IReadOnlyCollection<string> keys)
        {
            await Held.Task;
            return Stream.Null;
        }

        public Task<IAsyncDisposable> WatchEdgeAsync(ElementReference element, Func<Task> left) => PreventDefaultsAsync(element, []);
    }
}
