using System.Linq.Expressions;
using AngleSharp.Dom;
using Bunit;
using Bunit.TestDoubles;
using Hasana.Application.Filtering;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>The number of tasks beside each value of the Filter menu of a project, which comes late or not at all.</summary>
public sealed class FilterValueCountScreenTests : LocalisedContextBase
{
    private const long PROJECT = 5;

    private static readonly Expression<Func<ITaskFilterService, Task<FilterValueCounts>>> COUNTING = service => service.CountValuesAsync(default!, default);

    private static readonly TimeSpan PAUSE = TimeSpan.FromMilliseconds(200);

    private static readonly FilterChoices CHOICES = new(
        [new PersonSummary(1, "Huda", "huda@alnoor.example"), new PersonSummary(4, "Sara", "sara@alnoor.example")], [], [], [], [new TagSummary(9, "Urgent", TagColour.Red)],
        [new FilterCustomField("Size", CustomFieldKind.Dropdown, ["Falcon", "Hawk"])], [], [1, 4]);

    private readonly FakeTimeProvider _clock = new(DefaultServerAnswers.POSTED);
    private string? _text;

    public FilterValueCountScreenTests()
    {
        Services.AddSingleton<TimeProvider>(_clock);
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Server.Answer<ITaskFilterService, FilterChoices>(service => service.GetChoicesAsync(default, default), CHOICES);
        Server.Answer(COUNTING, Held(none: 1_200, ("1", 3), ("me", 1)));
    }

    [Theory]
    [InlineData("en", "1 task", "1,200 tasks", "3 tasks", "0 tasks")]
    [InlineData("ar", "مهمة واحدة", "1,200 مهمة", "3 مهام", "0 مهمة")]
    public async Task The_numbers_come_a_moment_after_the_field_opens_and_a_value_without_tasks_stays_in_its_place(string code, params string[] spoken)
    {
        UseLanguage(code);
        IRenderedComponent<FilterBuilder> menu = await OpenAsync();
        string[] order = Keys(menu);
        Assert.All(Lines(menu), line => Assert.Equal(string.Empty, NumberOf(line)));

        _clock.Advance(PAUSE - TimeSpan.FromMilliseconds(1));
        Assert.Empty(Asked());
        _clock.Advance(TimeSpan.FromMilliseconds(1));

        menu.WaitForAssertion(() => Assert.Equal(["1", "1,200", "3", "0"], Lines(menu).Select(NumberOf)));
        Assert.Equal(spoken, Lines(menu).Select(line => line.QuerySelector(".sr-only")!.TextContent));
        Assert.Equal([false, false, false, true], Lines(menu).Select(line => line.ClassList.Contains("is-empty")));
        Assert.Equal(order, Keys(menu));
        Assert.Equal((PROJECT, FilterField.Assignee), Assert.Single(Asked()) is var form ? (form.Page.ProjectId, form.Field.Field) : default);
        await menu.Find("#filter-new-values-4").ClickAsync();
        Assert.Equal(["4"], Assert.Single(FilterAddress.Read(_text)!.Conditions).Values);
        AssertFitsAPhone(menu);
    }

    [Fact]
    public async Task Moving_through_the_fields_asks_once_for_the_one_it_ends_on()
    {
        UseLanguage("en");
        IRenderedComponent<FilterBuilder> menu = await OpenAsync();
        foreach (string field in (string[])["Status", "DueDate", "Tag"])
        {
            _clock.Advance(PAUSE / 2);
            await menu.Find($"#filter-field-{field}").ClickAsync();
        }

        _clock.Advance(PAUSE);

        menu.WaitForAssertion(() => Assert.Equal(FilterField.Tag, Assert.Single(Asked()).Field.Field));
    }

    [Theory]
    [InlineData("Name")]
    [InlineData("RoundCount")]
    [InlineData("RelatedTo")]
    [InlineData("WhoMustAct")]
    [InlineData("Blocked")]
    public async Task A_field_without_counts_asks_for_none_and_keeps_no_room(string field)
    {
        UseLanguage("en");
        IRenderedComponent<FilterBuilder> menu = await OpenAsync();
        await menu.Find($"#filter-field-{field}").ClickAsync();

        _clock.Advance(PAUSE * 2);

        Assert.Empty(Asked());
        Assert.Empty(menu.FindAll(".filter-option-count"));
    }

    [Fact]
    public async Task A_date_asks_for_its_periods_and_the_days_asked_for()
    {
        UseLanguage("en");
        FilterDate days = new() { Kind = RelativeDay.NextDays, Count = 30 };
        Server.Answer(COUNTING, new FilterValueCounts(new Dictionary<string, int>(), [new FilterDateCount(FilterDate.Of(RelativeDay.Today), 2), new FilterDateCount(days, 8)]) { None = 5 });
        IRenderedComponent<FilterBuilder> menu = await OpenAsync(new FilterCondition { Field = FilterField.DueDate, Operator = FilterOperator.Is, Date = days });
        await menu.Find("#filter-field-DueDate").ClickAsync();

        _clock.Advance(PAUSE);

        menu.WaitForAssertion(() => Assert.Equal(("2", "8", "5"), (NumberOf(menu.Find("#filter-new-values-Today")), NumberOf(menu.Find("#filter-new-values-NextDays")), NumberOf(menu.Find("#filter-new-values--none")))));
        Assert.Contains(Asked()[^1].Dates, days.IsSameAs);
    }

    [Fact]
    public async Task A_pick_takes_the_numbers_off_at_once_and_waits_for_the_list_before_it_asks_again()
    {
        UseLanguage("en");
        IRenderedComponent<FilterBuilder> menu = await OpenAsync();
        _clock.Advance(PAUSE);
        menu.WaitForAssertion(() => Assert.Equal("3", NumberOf(menu.Find("#filter-new-values-1"))));
        TaskCompletionSource<FilterValueCounts> late = Server.HoldNext(COUNTING);

        await menu.Find("#filter-new-values-1").ClickAsync();
        Assert.All(Lines(menu), line => Assert.Equal(string.Empty, NumberOf(line)));
        Turn(menu, isRead: false);
        _clock.Advance(PAUSE * 5);
        Assert.Single(Asked());

        Turn(menu, isRead: true);
        _clock.Advance(PAUSE);
        menu.WaitForAssertion(() => Assert.Equal(2, Asked().Count));
        await menu.Find("#filter-new-values-4").ClickAsync();
        Assert.Equal(["1", "4"], Assert.Single(FilterAddress.Read(_text)!.Conditions).Values);
        late.SetResult(Held(none: 77, ("1", 77)));
        Turn(menu, isRead: false);

        Assert.All(Lines(menu), line => Assert.Equal(string.Empty, NumberOf(line)));
    }

    [Fact]
    public async Task A_late_answer_is_not_shown_for_another_field()
    {
        UseLanguage("en");
        TaskCompletionSource<FilterValueCounts> late = Server.Hold(COUNTING);
        IRenderedComponent<FilterBuilder> menu = await OpenAsync();
        _clock.Advance(PAUSE);
        menu.WaitForAssertion(() => Assert.Single(Asked()));

        await menu.Find("#filter-field-Requester").ClickAsync();
        late.SetResult(Held(none: 77, ("1", 77)));
        menu.Render();

        Assert.All(Lines(menu), line => Assert.Equal(string.Empty, NumberOf(line)));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public async Task Counts_that_fail_leave_the_menu_as_it_is_and_are_not_asked_for_again_until_the_field_is_opened_again(string code)
    {
        UseLanguage(code);
        Queue<Action> failures = new([() => Server.Refuse(COUNTING, Refusal.NoConnection), () => Server.Fault(COUNTING, new HttpRequestException("gone")), () => Server.Answer(COUNTING, FilterValueCounts.Unknown)]);
        IRenderedComponent<FilterBuilder> menu = await OpenAsync();
        int asked = 0;
        while (failures.TryDequeue(out Action? fail))
        {
            fail();
            _clock.Advance(PAUSE);
            asked++;
            menu.WaitForAssertion(() => Assert.Equal(asked, Asked().Count));
            menu.Render();
            _clock.Advance(PAUSE * 5);

            Assert.Equal(asked, Asked().Count);
            Assert.Empty(menu.FindAll("[role=alert], .loading"));
            Assert.All(Lines(menu), line => Assert.Equal(string.Empty, NumberOf(line)));
            await menu.Find("#filter-field-Status").ClickAsync();
            await menu.Find("#filter-field-Assignee").ClickAsync();
        }
    }

    [Fact]
    public async Task Closing_before_the_pause_is_over_asks_for_nothing()
    {
        UseLanguage("en");
        IRenderedComponent<FilterBuilder> menu = await OpenAsync();

        await menu.Find("#filter-show").ClickAsync();
        _clock.Advance(PAUSE * 5);

        Assert.Empty(Asked());
    }

    [Fact]
    public async Task Closing_while_the_numbers_are_on_their_way_shows_none_of_them_when_the_menu_opens_again()
    {
        UseLanguage("en");
        TaskCompletionSource<FilterValueCounts> late = Server.HoldNext(COUNTING);
        IRenderedComponent<FilterBuilder> menu = await OpenAsync();
        _clock.Advance(PAUSE);
        menu.WaitForAssertion(() => Assert.Single(Asked()));

        await menu.Find("#filter-show").ClickAsync();
        late.SetResult(Held(none: 77, ("1", 77)));
        await menu.Find("#filter-button").ClickAsync();
        Assert.All(Lines(menu), line => Assert.Equal(string.Empty, NumberOf(line)));
        _clock.Advance(PAUSE);

        menu.WaitForAssertion(() => Assert.Equal("3", NumberOf(menu.Find("#filter-new-values-1"))));
    }

    [Fact]
    public async Task The_page_of_a_project_that_shows_what_it_kept_asks_once_its_read_is_answered()
    {
        UseLanguage("en");
        string address = $"/projects/{DefaultServerAnswers.LAUNCH}";
        BunitNavigationManager navigation = Services.GetRequiredService<BunitNavigationManager>();
        navigation.NavigateTo(address);
        IRenderedComponent<ProjectPage> page = Render<ProjectPage>(parameters => parameters.Add(shown => shown.ProjectId, DefaultServerAnswers.LAUNCH));
        await page.WaitForElement("#filter-button").ClickAsync();
        page.WaitForElement("#filter-field-Status");
        _clock.Advance(PAUSE);
        page.WaitForAssertion(() => Assert.Single(Asked()));
        await page.Find("#filter-new-values-options button").ClickAsync();
        _clock.Advance(PAUSE);
        page.WaitForAssertion(() => Assert.Equal(2, Asked().Count));
        TaskCompletionSource<ProjectDetail> read = Server.HoldNext<IProjectService, ProjectDetail>(service => service.GetProjectAsync(default!, default));

        await page.Find("#filter-new-values-options button").ClickAsync();
        _clock.Advance(PAUSE * 5);
        Assert.Equal(2, Asked().Count);

        read.SetResult(DefaultServerAnswers.LAUNCH_DETAIL);
        page.WaitForAssertion(() =>
        {
            _clock.Advance(PAUSE);
            Assert.Equal(3, Asked().Count);
        });
    }

    [Fact]
    public async Task A_comparison_that_leaves_values_out_shows_no_numbers()
    {
        UseLanguage("en");
        IRenderedComponent<FilterBuilder> menu = await OpenAsync(new FilterCondition { Field = FilterField.Assignee, Operator = FilterOperator.IsNot, Values = ["1"] });

        _clock.Advance(PAUSE * 5);

        Assert.Empty(Asked());
        Assert.All(Lines(menu), line => Assert.Equal(string.Empty, NumberOf(line)));
    }

    [Theory]
    [InlineData("list", 1)]
    [InlineData("board", 1)]
    [InlineData("timeline", 0)]
    public async Task The_page_of_a_project_asks_only_while_the_menu_is_open_and_not_again_for_a_change_to_a_task(string view, int asked)
    {
        UseLanguage("en");
        Services.GetRequiredService<BunitNavigationManager>().NavigateTo($"/projects/{DefaultServerAnswers.LAUNCH}?view={view}");
        IRenderedComponent<ProjectPage> page = Render<ProjectPage>(parameters => parameters.Add(shown => shown.ProjectId, DefaultServerAnswers.LAUNCH));
        page.WaitForElement("#filter-button");
        _clock.Advance(PAUSE * 5);
        Assert.Empty(Asked());

        await page.Find("#filter-button").ClickAsync();
        page.WaitForElement("#filter-field-Status");
        _clock.Advance(PAUSE);
        page.WaitForAssertion(() => Assert.Equal(asked, Asked().Count));
        page.Render();
        _clock.Advance(PAUSE * 5);

        Assert.Equal(asked, Asked().Count);
    }

    private static FilterValueCounts Held(int none, params (string Value, int Count)[] values) => new(values.ToDictionary(item => item.Value, item => item.Count), []) { None = none };

    private static IReadOnlyList<IElement> Lines(IRenderedComponent<FilterBuilder> menu) => menu.FindAll("#filter-new-values-options button").ToList();

    private static string[] Keys(IRenderedComponent<FilterBuilder> menu) => Lines(menu).Select(line => line.Id!).ToArray();

    private static string NumberOf(IElement line) => line.QuerySelector(".filter-option-count")!.TextContent;

    private static CountedPage PageOf(string? text, bool isRead) => new(new ProjectQuery { ProjectId = PROJECT, Where = FilterAddress.Read(text) }, isRead, text);

    private IReadOnlyList<ValueCountForm> Asked() => Server.Sent<ITaskFilterService, ValueCountForm>(service => service.CountValuesAsync(default!, default));

    /// <summary>Gives the menu the filter it wrote, as its page does, which has read its tasks by it or not yet.</summary>
    private void Turn(IRenderedComponent<FilterBuilder> menu, bool isRead) =>
        menu.Render(parameters => parameters.Add(shown => shown.Text, _text).Add(shown => shown.Counted, PageOf(_text, isRead)));

    private async Task<IRenderedComponent<FilterBuilder>> OpenAsync(params FilterCondition[] conditions)
    {
        _text = FilterAddress.Write(new FilterGroup { Conditions = [.. conditions] });
        IRenderedComponent<FilterBuilder> menu = Render<FilterBuilder>(parameters => parameters
            .Add(shown => shown.ProjectId, PROJECT).Add(shown => shown.Text, _text).Add(shown => shown.TextChanged, text => _text = text).Add(shown => shown.Counted, PageOf(_text, true)));
        await menu.Find("#filter-button").ClickAsync();
        return menu;
    }
}
