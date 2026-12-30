using Hasana.Application.Decisions;
using Hasana.Application.Filtering;
using Hasana.Application.MyWork;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

public sealed class PersonPageTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _huda = null!;
    private TestWorkspace.Member _omar = null!;
    private long _art;
    private long _project;
    private long _secret;

    private DateOnly Today => DateOnly.FromDateTime(_workspace.Server.Clock.GetUtcNow().UtcDateTime);

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _huda = await _workspace.AddPersonToAsync("Huda Karim", (_art, TeamRole.Member));
        _omar = await _workspace.AddPersonToAsync("Omar Haddad", (await _workspace.CreateTeamAsync("Engineering"), TeamRole.Member));
        _project = await _mona.CreateProjectAsync("Spring release", _art);
        _secret = await _mona.CreateProjectAsync("Secret plans", (_art, ItemVisibility.Private));
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_persons_page_names_them_and_their_teams()
    {
        long build = await _workspace.CreateTeamAsync("Build");
        await _workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = build, PersonId = _mona.Id, Role = TeamRole.Lead }, Ct);

        PersonDetail page = await PageAsync(_omar);

        Assert.Equal((_mona.Id, "Mona Al-Saud", false), (page.Id, page.Name, page.IsDeactivated));
        Assert.Contains('@', page.Email);
        Assert.Equal([(_art, "Art"), (build, "Build")], page.Teams.Select(team => (team.Id, team.Name)));
        Assert.Empty(page.Groups);
        Assert.Empty(page.CompletedThisWeek);
    }

    [Fact]
    public async Task The_admins_list_names_each_persons_teams_but_retired_ones()
    {
        long build = await _workspace.CreateTeamAsync("Build");
        long closed = await _workspace.CreateTeamAsync("Closed");
        await _workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = build, PersonId = _mona.Id, Role = TeamRole.Lead }, Ct);
        await _workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = closed, PersonId = _mona.Id, Role = TeamRole.Member }, Ct);
        await _workspace.Server.Api<ITeamRemovalService>(_workspace.Admin.Browser).RetireAsync(closed, Ct);

        IReadOnlyList<ListedPerson> people = await _workspace.Server.Api<IPersonService>(_workspace.Admin.Browser).ListAsync(Ct);

        Assert.Equal([(_art, "Art"), (build, "Build")], people.Single(person => person.Id == _mona.Id).Teams.Select(team => (team.Id, team.Name)));
        Assert.Equal(["Art"], people.Single(person => person.Id == _huda.Id).Teams.Select(team => team.Name));
    }

    [Fact]
    public async Task A_deactivated_person_keeps_their_page_and_an_unknown_one_has_none()
    {
        long task = await _mona.QuickAddOwnAsync(_project, "Sketch");
        await _workspace.Server.Api<IPersonService>(_workspace.Admin.Browser).DeactivateAsync(_mona.Id, Ct);

        PersonDetail page = await PageAsync(_omar);

        Assert.True(page.IsDeactivated);
        Assert.Equal([task], IdsOf(page, PersonTaskGroupKind.NoDueDate));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPerson, () => PagesOf(_omar).GetPageAsync(new PersonPageQuery { PersonId = TestWorkspace.UNKNOWN_ID }, Ct));
    }

    [Fact]
    public async Task Open_tasks_stand_by_when_they_are_due_with_the_newest_first_and_those_closed_lately_apart()
    {
        long old = await _mona.QuickAddOwnAsync(_project, "Old");
        await CloseAsync(old);
        _workspace.Server.Clock.Advance(TimeSpan.FromDays(8));
        long late = await AddDueAsync("Late", -1);
        long today = await AddDueAsync("Today", 0);
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        long alsoToday = await AddDueAsync("Also today", 0);
        long later = await AddDueAsync("Later", 7);
        long undated = await _mona.QuickAddOwnAsync(_project, "Undated");
        long closed = await _mona.QuickAddOwnAsync(_project, "Closed");
        await CloseAsync(closed);
        await _huda.QuickAddOwnAsync(_project, "Not theirs");

        PersonDetail page = await PageAsync(_omar);

        Assert.Equal([PersonTaskGroupKind.Overdue, PersonTaskGroupKind.ThisWeek, PersonTaskGroupKind.Later, PersonTaskGroupKind.NoDueDate], page.Groups.Select(group => group.Kind));
        Assert.Equal([late], IdsOf(page, PersonTaskGroupKind.Overdue));
        Assert.Equal([alsoToday, today], IdsOf(page, PersonTaskGroupKind.ThisWeek));
        Assert.Equal([later], IdsOf(page, PersonTaskGroupKind.Later));
        Assert.Equal([undated], IdsOf(page, PersonTaskGroupKind.NoDueDate));
        Assert.Equal([closed], page.CompletedThisWeek.Select(row => row.Task.Id));
    }

    [Fact]
    public async Task This_week_ends_with_the_last_day_of_the_working_week_and_a_paused_task_past_its_date_is_not_overdue()
    {
        long saturday = await AddDueAsync("Saturday", 4);
        long sunday = await AddDueAsync("Sunday", 5);
        long paused = await AddDueAsync("Paused", -1);
        await _workspace.PauseAsync(paused);

        PersonDetail page = await PageAsync(_omar);

        Assert.Equal([paused, saturday], IdsOf(page, PersonTaskGroupKind.ThisWeek));
        Assert.Equal([sunday], IdsOf(page, PersonTaskGroupKind.Later));
    }

    [Fact]
    public async Task A_teams_work_counts_what_each_members_page_shows_the_reader()
    {
        await AddDueAsync("Late", -1);
        await AddDueAsync("Later", 7);
        await CloseAsync(await _mona.QuickAddOwnAsync(_project, "Closed"));
        await _mona.QuickAddOwnAsync(_secret, "Hidden");
        await _omar.QuickAddOwnAsync(await _omar.CreateProjectAsync("Engine", (await PagesOf(_omar).GetPageAsync(new PersonPageQuery { PersonId = _omar.Id }, Ct)).Teams[0].Id), "Not in the team");

        Assert.Equal([new MemberWork(_mona.Id, 3, 1)], await PagesOf(_huda).GetTeamWorkAsync(_art, Ct));
        Assert.Equal([new MemberWork(_mona.Id, 2, 1)], await PagesOf(_omar).GetTeamWorkAsync(_art, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTeam, () => PagesOf(_omar).GetTeamWorkAsync(TestWorkspace.UNKNOWN_ID, Ct));

        await _workspace.Server.Api<IPersonService>(_workspace.Admin.Browser).DeactivateAsync(_mona.Id, Ct);
        Assert.Empty(await PagesOf(_huda).GetTeamWorkAsync(_art, Ct));
    }

    [Fact]
    public async Task Tasks_of_a_Private_project_show_to_its_readers_alone_and_nothing_tells_others_of_them()
    {
        long open = await _mona.QuickAddOwnAsync(_project, "Open");
        long hidden = await _mona.QuickAddOwnAsync(_secret, "Hidden");
        long closed = await _mona.QuickAddOwnAsync(_secret, "Hidden and closed");
        await CloseAsync(closed);

        PersonDetail forTeam = await PageAsync(_huda);
        PersonDetail forOther = await PageAsync(_omar);

        Assert.Equal([hidden, open], IdsOf(forTeam, PersonTaskGroupKind.NoDueDate));
        Assert.Equal([(_secret, "Secret plans"), (_project, "Spring release")], forTeam.Groups[0].Rows.Select(row => (row.ProjectId!.Value, row.ProjectName!)));
        Assert.Equal([closed], forTeam.CompletedThisWeek.Select(row => row.Task.Id));
        Assert.Equal([open], IdsOf(forOther, PersonTaskGroupKind.NoDueDate));
        Assert.Single(forOther.Groups);
        Assert.Empty(forOther.CompletedThisWeek);
    }

    [Fact]
    public async Task A_task_read_through_one_subtask_counts_no_others()
    {
        long parent = await _mona.QuickAddOwnAsync(_secret, "Hidden");
        long shared = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = parent, Name = "Shared" }, Ct);
        await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = parent, Name = "Not shared" }, Ct);
        await _mona.DescribeAsync(shared, $"Ask [](hasana:person/{_omar.Id})");

        Assert.Equal(1, Assert.Single((await PageAsync(_omar)).Groups[0].Rows).Task.SubtaskCount);
        Assert.Equal(2, Assert.Single((await PageAsync(_huda)).Groups[0].Rows).Task.SubtaskCount);
    }

    [Fact]
    public async Task The_page_keeps_neither_the_persons_own_order_and_sections_nor_the_reviews_and_decisions_they_owe()
    {
        long first = await _mona.QuickAddOwnAsync(_project, "First");
        long second = await _mona.QuickAddOwnAsync(_project, "Second");
        long reviewed = await _huda.QuickAddOwnAsync(_project, "Reviewed");
        await _huda.RequestApprovalAsync(reviewed, _mona);
        await _huda.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = await _huda.QuickAddOwnAsync(_project, "Decided"), Question = "Which?", DeciderId = _mona.Id }, Ct);
        IMyWorkService myWork = _workspace.Server.Api<IMyWorkService>(_mona.Browser);
        long section = await myWork.AddSectionAsync(new NewMyTaskSectionForm { Name = "Someday" }, Ct);
        await myWork.MoveAsync(new MoveMyTaskForm { TaskId = second, SectionId = section }, Ct);

        PersonDetail page = await PageAsync(_huda);

        Assert.Equal([second, first], page.Groups.SelectMany(group => group.Rows).Select(row => row.Task.Id));
    }

    [Fact]
    public async Task A_filter_narrows_the_open_and_the_closed_tasks()
    {
        long poster = await _mona.QuickAddOwnAsync(_project, "Poster");
        await AddDueAsync("Sketch", 1);
        await CloseAsync(await AddDueAsync("Closed", 1));
        FilterGroup undated = new() { Conditions = [new FilterCondition { Field = FilterField.DueDate, Operator = FilterOperator.IsEmpty }] };

        PersonDetail page = await PagesOf(_omar).GetPageAsync(new PersonPageQuery { PersonId = _mona.Id, Where = undated }, Ct);

        Assert.Equal([poster], page.Groups.SelectMany(group => group.Rows).Select(row => row.Task.Id));
        Assert.Empty(page.CompletedThisWeek);
    }

    [Fact]
    public async Task A_row_says_whether_the_reader_may_change_its_task()
    {
        await _mona.QuickAddOwnAsync(_project, "Sketch");

        Assert.True(Assert.Single((await PageAsync(_mona)).Groups[0].Rows).CanChange);
        Assert.True(Assert.Single((await PageAsync(_huda)).Groups[0].Rows).CanChange);
        Assert.False(Assert.Single((await PageAsync(_omar)).Groups[0].Rows).CanChange);
    }

    [Fact]
    public async Task A_Mention_of_a_person_links_to_their_page()
    {
        long task = await _mona.QuickAddAsync(_project, "Sketch");
        await _mona.DescribeAsync(task, $"Ask [](hasana:person/{_huda.Id})");

        Assert.Contains($"<a href=\"/people/{_huda.Id}\" class=\"mention\" data-kind=\"person\" dir=\"auto\">Huda Karim</a>", (await _omar.Tasks.GetTaskAsync(task, Ct)).DescriptionHtml);
    }

    private static IEnumerable<long> IdsOf(PersonDetail page, PersonTaskGroupKind kind) => page.Groups.Single(group => group.Kind == kind).Rows.Select(row => row.Task.Id);

    private async Task<long> AddDueAsync(string name, int daysAhead)
    {
        long task = await _mona.QuickAddOwnAsync(_project, name);
        await _mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(task, Today.AddDays(daysAhead)), Ct);
        return task;
    }

    private Task CloseAsync(long task) => _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = WorkStatus.Done }, Ct);

    private IPersonPageService PagesOf(TestWorkspace.Member reader) => _workspace.Server.Api<IPersonPageService>(reader.Browser);

    private Task<PersonDetail> PageAsync(TestWorkspace.Member reader) => PagesOf(reader).GetPageAsync(new PersonPageQuery { PersonId = _mona.Id }, Ct);
}
