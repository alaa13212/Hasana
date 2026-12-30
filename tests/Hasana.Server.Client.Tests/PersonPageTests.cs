using Bunit;
using Bunit.TestDoubles;
using Hasana.Application.Filtering;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Localisation;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class PersonPageTests : LocalisedContextBase
{
    private const long SARA = 7;
    private const long MONA = 8;

    private static readonly DateOnly TODAY = new(2026, 12, 8);

    private static readonly PersonDetail PAGE = new(SARA, "Sara Nasser", false, [new PersonTeam(3, "Art"), new PersonTeam(4, "Build")],
        [
            new PersonTaskGroup(PersonTaskGroupKind.Overdue, [Row(new TaskRow(11, "Rig the cape", WorkStatus.ToDo, 0) { DueDate = TODAY.AddDays(-2) }) with { CanChange = false }]),
            new PersonTaskGroup(PersonTaskGroupKind.ThisWeek, [Row(new TaskRow(12, "Judge the walk", WorkStatus.ToDo, 0) { DueDate = TODAY.AddDays(2) }), Row(new TaskRow(13, "Pick a palette", WorkStatus.ToDo, 0) { DueDate = TODAY })]),
            new PersonTaskGroup(PersonTaskGroupKind.Later, [Row(new TaskRow(14, "Light the set", WorkStatus.ToDo, 0) { DueDate = TODAY.AddDays(20) })]),
            new PersonTaskGroup(PersonTaskGroupKind.NoDueDate, [Row(new TaskRow(15, "Hang the lamp", WorkStatus.ToDo, 0)) with { ProjectId = null, ProjectName = null }]),
        ],
        [Row(new TaskRow(31, "Block the shot", WorkStatus.Done, 0))]);

    private static readonly PersonDetail MONA_PAGE = new(MONA, "Mona", false, [new PersonTeam(DefaultServerAnswers.CHARACTERS, "Art")], [], []);

    private readonly StubBrowserDocument _document = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(TODAY, new TimeOnly(9, 0), TimeSpan.Zero));

    private BunitNavigationManager Navigation => Services.GetRequiredService<BunitNavigationManager>();

    public PersonPageTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Services.AddSingleton<IBrowserDocument>(_document);
        Services.AddSingleton<TimeProvider>(_clock);
        Answer(PAGE);
    }

    [Theory]
    [InlineData("en", "Overdue", "This week", "Later", "No due date", "Completed this week")]
    [InlineData("ar", "متأخرة", "هذا الأسبوع", "لاحقًا", "بدون تاريخ استحقاق", "المكتمل هذا الأسبوع")]
    public void The_page_names_the_person_and_their_teams_and_lists_their_tasks_by_when_they_are_due(string code, string overdue, string week, string later, string undated, string completed)
    {
        UseLanguage(code);

        IRenderedComponent<PersonPage> page = Show();

        Assert.Equal("Sara Nasser", page.Find("h1").TextContent.Trim());
        Assert.Single(page.FindAll(".page-head > .avatar-initials"));
        Assert.Equal([("Art", "/teams/3"), ("Build", "/teams/4")], page.FindAll("a.person-team").Select(team => (team.TextContent, team.GetAttribute("href")!)));
        Assert.Equal([(overdue, "1"), (week, "2"), (later, "1"), (undated, "1")],
            page.FindAll(".task-section > .section-heading").Select(heading => (heading.QuerySelector("h2")!.TextContent.Trim(), heading.QuerySelector(".section-count")!.TextContent)));
        Assert.Equal([11L, 12, 13, 14, 15], Shown(page));
        Assert.Equal("Spring release", page.Find("#person-task-11 .task-cell-lead").TextContent.Trim());
        Assert.Equal((completed, "false"), (page.Find("#person-completed-fold").Children[1].TextContent, page.Find("#person-completed-fold").GetAttribute("aria-expanded")));
        page.Find("#person-completed-fold").Click();
        Assert.Equal([11L, 12, 13, 14, 15, 31], Shown(page));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Assign a task", "You cannot assign tasks in this project to Sara Nasser, so the task will have no assignee.")]
    [InlineData("ar", "إسناد مهمة", "لا يمكنك إسناد مهام هذا المشروع إلى Sara Nasser، لذا ستبقى المهمة بلا مُسنَد إليه.")]
    public async Task A_task_is_begun_for_the_person_in_the_one_project_of_their_teams_and_says_when_they_are_out_of_reach(string code, string assign, string beyond)
    {
        UseLanguage(code);
        Answer(PAGE with { Email = "sara@alnoor.example", Teams = [new PersonTeam(DefaultServerAnswers.CHARACTERS, "Art")] });
        DefaultServerAnswers.AnswerRights(Server, _ => TemplateAnswers.WORKS_ON_PROJECTS);
        Server.Answer<ITaskService, NewTaskReach>(service => service.GetNewTaskReachAsync(0, default), new NewTaskReach([PersonSummary.Named(SARA, "Sara Nasser")], false));
        Server.Answer<ITaskService, long>(service => service.CreateTaskAsync(default!, default), 11);
        IRenderedComponent<PersonPage> page = Show();
        Assert.Equal("mailto:sara@alnoor.example", page.Find("#person-email").GetAttribute("href"));
        Assert.Equal(assign, page.Find("#assign-to-person").TextContent.Trim());

        await page.Find("#assign-to-person").ClickAsync();
        Assert.Equal("Sara Nasser", page.Find("#new-task-assignee bdi").TextContent);
        Assert.Empty(page.FindAll("#new-task-beyond-reach"));
        await page.Find("#new-task-name").ChangeAsync("Draw the map");
        await page.Find("#new-task-form").SubmitAsync();
        Assert.Equal((SARA, DefaultServerAnswers.LAUNCH), Assert.Single(Server.Sent<ITaskService, NewTaskForm>(service => service.CreateTaskAsync(default!, default)).Select(form => (form.AssigneeId!.Value, form.ProjectId!.Value))));

        Server.Answer<ITaskService, NewTaskReach>(service => service.GetNewTaskReachAsync(0, default), NewTaskReach.NONE);
        IRenderedComponent<PersonPage> other = Show();
        await other.Find("#assign-to-person").ClickAsync();
        Assert.Equal(beyond, other.Find("#new-task-beyond-reach").TextContent);
        AssertFitsAPhone(other);
    }

    [Fact]
    public async Task Another_persons_page_closes_a_new_task_that_nothing_was_typed_in()
    {
        IRenderedComponent<PersonPage> page = ShowInTeam();
        await page.Find("#assign-to-person").ClickAsync();
        Assert.Single(page.FindAll("#new-task-pane"));

        await GoToMonaAsync(page);

        Assert.Empty(page.FindAll("#new-task-pane"));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public async Task Another_persons_page_keeps_what_was_typed_and_gives_the_task_to_them_once_they_are_read(string code)
    {
        UseLanguage(code);
        IRenderedComponent<PersonPage> page = await TypeInTeamAsync();
        TaskCompletionSource<PersonDetail> reading = Server.HoldNext<IPersonPageService, PersonDetail>(service => service.GetPageAsync(default!, default));

        await GoToMonaAsync(page);
        Assert.Empty(page.FindAll("#new-task-assignee"));
        Task sending = page.Find("#new-task-form").SubmitAsync();
        Assert.Empty(Created());
        reading.SetResult(MONA_PAGE);
        await sending;

        page.WaitForAssertion(() => Assert.Equal(("Draw the map", MONA), (Assert.Single(Created()).Name, Created()[0].AssigneeId!.Value)));
    }

    [Theory]
    [InlineData("en", Refusal.NoConnection, "There is no connection, so this is not possible now.")]
    [InlineData("ar", Refusal.NoConnection, "لا يوجد اتصال، فلا يمكن فعل هذا الآن.")]
    [InlineData("en", Refusal.UnknownPerson, null)]
    public async Task A_person_who_cannot_be_read_has_creating_refused_and_what_was_typed_stays(string code, Refusal reason, string? words)
    {
        UseLanguage(code);
        IRenderedComponent<PersonPage> page = await TypeInTeamAsync();
        Server.Refuse<IPersonPageService, PersonDetail>(service => service.GetPageAsync(default!, default), reason);

        await GoToMonaAsync(page);
        await page.Find("#new-task-form").SubmitAsync();

        page.WaitForAssertion(() => Assert.Contains(words ?? Services.GetRequiredService<IStringLocalizer<Strings>>().Name(reason), page.Find("#new-task-form").TextContent));
        Assert.Equal("Draw the map", page.Find("#new-task-name").GetAttribute("value"));
        Assert.Empty(Created());
        AssertFitsAPhone(page);

        await page.Find("#close-new-task").ClickAsync();
        await page.Find("#new-task-leave").ClickAsync();
        Assert.Empty(page.FindAll("#new-task-pane"));
    }

    [Fact]
    public async Task A_person_whose_read_never_answers_has_creating_refused_in_the_end()
    {
        UseLanguage("en");
        IRenderedComponent<PersonPage> page = await TypeInTeamAsync();
        Server.Hold<IPersonPageService, PersonDetail>(service => service.GetPageAsync(default!, default));

        await GoToMonaAsync(page);
        Task sending = page.Find("#new-task-form").SubmitAsync();
        Assert.False(sending.IsCompleted);
        _clock.Advance(NewTaskPane.READ_LIMIT);
        await sending;

        page.WaitForAssertion(() => Assert.Contains("There is no connection, so this is not possible now.", page.Find("#new-task-form").TextContent));
        Assert.Equal("Draw the map", page.Find("#new-task-name").GetAttribute("value"));
        Assert.Empty(Created());
    }

    [Fact]
    public async Task Projects_that_cannot_be_read_for_the_next_person_leave_what_was_typed_until_they_can()
    {
        UseLanguage("en");
        IRenderedComponent<PersonPage> page = await TypeInTeamAsync();
        Server.Refuse<ITaskService, NewTaskReach>(service => service.GetNewTaskReachAsync(0, default), Refusal.NoConnection);

        await GoToMonaAsync(page);
        await page.Find("#new-task-form").SubmitAsync();
        page.WaitForAssertion(() => Assert.Contains("There is no connection, so this is not possible now.", page.Find("#new-task-form").TextContent));
        AnswerReach();
        await page.Find("#new-task-form").SubmitAsync();

        page.WaitForAssertion(() => Assert.Equal(("Draw the map", MONA), (Assert.Single(Created()).Name, Created()[0].AssigneeId!.Value)));
    }

    [Theory]
    [InlineData("en", "Overdue", "No due date")]
    [InlineData("ar", "متأخرة", "بدون تاريخ استحقاق")]
    public void The_board_shows_a_column_per_group_and_opens_a_task_in_place(string code, string first, string last)
    {
        UseLanguage(code);
        Navigation.NavigateTo("/people/7?view=board");

        IRenderedComponent<PersonPage> page = Show();

        Assert.Equal([$"{first}1", $"{last}1"], new[] { page.FindAll(".board-column h2")[0], page.FindAll(".board-column h2")[^1] }.Select(heading => heading.TextContent.Trim()));
        Assert.Equal(["person-card-12", "person-card-13"], page.FindAll("#person-column-ThisWeek article").Select(card => card.Id));
        Assert.Equal("/people/7?view=board&task=11", page.Find("#person-card-11 a.row-link").GetAttribute("href"));
        Assert.Empty(page.FindAll("#person-card-31"));
        page.Find("#person-completed-fold").Click();
        Assert.Single(page.FindAll("#person-card-31"));
        AssertFitsAPhone(page);
    }

    [Fact]
    public void A_phone_shows_the_list_whatever_the_address_says()
    {
        UseLanguage("en");
        _document.IsPhone = true;
        Navigation.NavigateTo("/people/7?view=board");

        IRenderedComponent<PersonPage> page = Show();

        Assert.Equal([11L, 12, 13, 14, 15], Shown(page));
        Assert.Empty(page.FindAll("#view-tabs, #person-board"));
    }

    [Theory]
    [InlineData("en", "Last assigned")]
    [InlineData("ar", "الأحدث إسنادًا")]
    public void Sorting_by_Due_date_orders_each_group_and_stays_in_the_address(string code, string lastAssigned)
    {
        UseLanguage(code);
        Navigation.NavigateTo("/people/7");
        IRenderedComponent<PersonPage> page = Show();
        page.Find("#sort-menu").Click();
        Assert.Equal(lastAssigned, page.Find("#task-sort-Position").TextContent.Trim());
        Assert.Equal(["Position", "Name", "Status", "DueDate", "CreatedAt"], page.FindAll("#sort-panel button").Select(choice => choice.Id!.Split('-')[^1]));

        page.Find("#task-sort-DueDate").Click();

        Assert.EndsWith("/people/7?sort=DueDate", Navigation.Uri);
        Assert.Equal([11L, 13, 12, 14, 15], Shown(Show()));
    }

    [Fact]
    public void Folding_a_group_hides_its_tasks_and_asks_the_server_nothing()
    {
        UseLanguage("en");
        IRenderedComponent<PersonPage> page = Show();

        page.Find("#person-group-ThisWeek-fold").Click();

        Assert.Equal([11L, 14, 15], Shown(page));
        Assert.Single(Asked());
    }

    [Theory]
    [InlineData("en", "No tasks match this filter.", "No open tasks to show.")]
    [InlineData("ar", "لا توجد مهام تطابق عامل التصفية.", "لا توجد مهام مفتوحة لعرضها.")]
    public void An_empty_page_tells_whether_a_filter_is_on_and_a_filter_can_be_cleared(string code, string noMatch, string nothing)
    {
        UseLanguage(code);
        Answer(PAGE with { Teams = [], Groups = [], CompletedThisWeek = [] });
        Navigation.NavigateTo("/people/7".WithFilter(FilterAddress.Write(ReadyFilters.Of(ReadyFilter.Late))));

        IRenderedComponent<PersonPage> page = Show();

        Assert.StartsWith(noMatch, page.Find("#no-open-tasks").TextContent.Trim());
        Assert.Equal((SARA, FilterAddress.Write(ReadyFilters.Of(ReadyFilter.Late))), (Asked()[^1].PersonId, FilterAddress.Write(Asked()[^1].Where)));
        page.Find("#clear-filter").Click();
        Assert.EndsWith("/people/7", Navigation.Uri);
        Assert.Equal(nothing, Show().Find("#no-open-tasks").TextContent.Trim());
    }

    [Fact]
    public void A_filter_that_matches_closed_tasks_alone_says_that_none_is_open()
    {
        UseLanguage("en");
        Answer(PAGE with { Groups = [] });
        Navigation.NavigateTo("/people/7".WithFilter(FilterAddress.Write(ReadyFilters.Of(ReadyFilter.Late))));

        IRenderedComponent<PersonPage> page = Show();

        Assert.StartsWith("No open tasks to show.", page.Find("#no-open-tasks").TextContent.Trim());
        Assert.Equal([31L], Shown(page));
    }

    [Fact]
    public void A_filter_opens_the_fold_of_closed_tasks_by_itself()
    {
        UseLanguage("en");
        Navigation.NavigateTo("/people/7".WithFilter(FilterAddress.Write(ReadyFilters.Of(ReadyFilter.Late))));

        IRenderedComponent<PersonPage> page = Show();
        Assert.Contains(31L, Shown(page));
        page.Find("#person-completed-fold").Click();

        Assert.DoesNotContain(31L, Shown(page));
    }

    [Theory]
    [InlineData("en", "This person does not exist.")]
    [InlineData("ar", "هذا الشخص غير موجود.")]
    public void An_unknown_person_has_no_page(string code, string words)
    {
        UseLanguage(code);
        Server.Refuse<IPersonPageService, PersonDetail>(service => service.GetPageAsync(default!, default), Refusal.UnknownPerson);

        IRenderedComponent<PersonPage> page = Show();

        Assert.Equal(words, page.Find("h1").TextContent.Trim());
        Assert.Empty(page.FindAll(".view-bar, .alert"));
    }

    [Theory]
    [InlineData("en", "Deactivated")]
    [InlineData("ar", "معطَّل")]
    public void A_deactivated_person_is_marked(string code, string words)
    {
        UseLanguage(code);
        Assert.Empty(Show().FindAll("#person-deactivated"));
        Answer(PAGE with { IsDeactivated = true });

        Assert.Equal(words, Show().Find("#person-deactivated").TextContent);
    }

    [Fact]
    public void Ticking_a_task_completes_it_for_who_may_change_it_and_reads_the_page_again()
    {
        UseLanguage("en");
        IRenderedComponent<PersonPage> page = Show();
        Assert.True(page.Find("#check-11").HasAttribute("aria-disabled"));

        page.Find("#check-12").Click();

        Assert.Equal([(12L, WorkStatus.Done)], Server.Sent<ITaskService, TaskStatusForm>(service => service.SetStatusAsync(default!, default)).Select(form => (form.TaskId, form.Status)));
        Assert.Equal(2, Asked().Count);
    }

    [Fact]
    public async Task The_page_follows_the_projects_its_tasks_open_in_and_a_task_in_none()
    {
        UseLanguage("en");
        StubChangeFeed feed = new();
        Services.AddSingleton<IChangeFeed>(feed);
        IRenderedComponent<PersonPage> page = Show();

        Assert.Equal([new LiveItem(LiveItemKind.Project, 1), new LiveItem(LiveItemKind.Task, 15)], feed.Watching.OrderBy(item => item.Id));
        await page.InvokeAsync(() => feed.RaiseAsync(new LiveItem(LiveItemKind.Project, 1)));

        Assert.Equal(2, Asked().Count);
    }

    [Fact]
    public async Task A_page_whose_rights_are_known_at_once_shows_its_first_rows_and_the_rest_once_those_are_drawn()
    {
        TaskCompletionSource drawn = new();
        _document.Drawn = drawn.Task;
        List<PersonTaskRow> rows = Enumerable.Range(1, TaskRowEditing.FIRST_ROWS + 1).Select(id => Row(new TaskRow(id, $"Shot {id}", WorkStatus.ToDo, 0))).ToList();
        Answer(PAGE with { Groups = [new PersonTaskGroup(PersonTaskGroupKind.NoDueDate, rows)], CompletedThisWeek = [] });
        IRenderedComponent<PersonPage> page = Show();
        page.WaitForElement("#person-task-1");
        Assert.Equal(rows.SkipLast(1).Select(row => row.Task.Id), Shown(page));

        await page.InvokeAsync(drawn.SetResult);

        page.WaitForAssertion(() => Assert.Equal(rows.Select(row => row.Task.Id), Shown(page)));
    }

    private static PersonTaskRow Row(TaskRow task) => new(task, 1, "Spring release", true);

    /// <summary>The ids of the tasks in sight, in the order they stand.</summary>
    private static IEnumerable<long> Shown(IRenderedComponent<PersonPage> page) =>
        page.FindAll("div:not([hidden]) > ul > li[id^=person-task-]").Select(task => long.Parse(task.Id!.Split('-')[^1], System.Globalization.CultureInfo.InvariantCulture));

    private IReadOnlyList<PersonPageQuery> Asked() => Server.Sent<IPersonPageService, PersonPageQuery>(service => service.GetPageAsync(default!, default));

    private static async Task GoToMonaAsync(IRenderedComponent<PersonPage> page)
    {
        NavigationManager navigation = page.Services.GetRequiredService<NavigationManager>();
        await page.InvokeAsync(() => navigation.NavigateTo(PersonLink.PathOf(MONA)));
        Assert.EndsWith(PersonLink.PathOf(MONA), navigation.Uri, StringComparison.Ordinal);
        page.Render(parameters => parameters.Add(shown => shown.PersonId, MONA));
    }

    private IReadOnlyList<NewTaskForm> Created() => Server.Sent<ITaskService, NewTaskForm>(service => service.CreateTaskAsync(default!, default));

    /// <summary>The page of Sara, who like Mona is in the team that has the one project a task can go to.</summary>
    private IRenderedComponent<PersonPage> ShowInTeam()
    {
        Answer(PAGE with { Teams = MONA_PAGE.Teams });
        DefaultServerAnswers.AnswerRights(Server, _ => TemplateAnswers.WORKS_ON_PROJECTS);
        AnswerReach();
        Server.Answer<ITaskService, long>(service => service.CreateTaskAsync(default!, default), 11);
        Navigation.NavigateTo(PersonLink.PathOf(SARA));
        IRenderedComponent<PersonPage> page = Show();
        Answer(MONA_PAGE);
        return page;
    }

    private void AnswerReach() =>
        Server.Answer<ITaskService, NewTaskReach>(service => service.GetNewTaskReachAsync(0, default), new NewTaskReach([PersonSummary.Named(SARA, "Sara Nasser"), PersonSummary.Named(MONA, "Mona")], false));

    /// <summary>The page of Sara with a name typed for a new task of hers.</summary>
    private async Task<IRenderedComponent<PersonPage>> TypeInTeamAsync()
    {
        IRenderedComponent<PersonPage> page = ShowInTeam();
        await page.Find("#assign-to-person").ClickAsync();
        await page.Find("#new-task-name").InputAsync("Draw the map");
        await page.Find("#new-task-name").ChangeAsync("Draw the map");
        return page;
    }

    private void Answer(PersonDetail page) => Server.Answer<IPersonPageService, PersonDetail>(service => service.GetPageAsync(default!, default), page);

    private IRenderedComponent<PersonPage> Show() =>
        RenderSignedIn<PersonPage>(new SignedInPerson(1, "Huda", IsWorkspaceAdmin: false, HasLetterShortcuts: true), page => page.Add(shown => shown.PersonId, SARA));
}
