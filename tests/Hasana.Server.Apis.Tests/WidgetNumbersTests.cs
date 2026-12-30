using System.Text;
using Hasana.Application.Attachments;
using Hasana.Application.Decisions;
using Hasana.Application.Filtering;
using Hasana.Application.HomePages;
using Hasana.Application.Projects;
using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Application.WizardRounds;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Domain.WizardRounds;

namespace Hasana.Server.Apis.Tests;

/// <summary>What the My numbers and Team numbers Widgets count, and what Search lists behind each number.</summary>
public sealed class WidgetNumbersTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateOnly TODAY = new(2026, 12, 8);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;

    /// <summary>Is a member of Art.</summary>
    private TestWorkspace.Member _mona = null!;

    /// <summary>Leads Art, which Print is below.</summary>
    private TestWorkspace.Member _tariq = null!;

    /// <summary>Is in no team.</summary>
    private TestWorkspace.Member _omar = null!;

    private long _art;
    private long _print;
    private long _sales;
    private long _project;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _print = await _workspace.CreateTeamAsync("Print", _art);
        _sales = await _workspace.CreateTeamAsync("Sales");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _tariq = await _workspace.AddPersonToAsync("Tariq Mansour", (_art, TeamRole.Lead));
        _omar = await _workspace.AddPersonAsync("Omar Salem");
        _project = await _mona.CreateProjectAsync("Spring release", (_art, ItemVisibility.Private));
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task My_numbers_count_every_subtask_of_mine_and_what_I_completed_in_30_days()
    {
        Assert.Equal(new MyNumbers(0, 0, 0, 0, 0), await Numbers(_mona).GetMineAsync(Ct));
        await CompleteAsync(await _mona.QuickAddOwnAsync(_project, "Long ago"));
        _workspace.Server.Clock.Advance(TimeSpan.FromDays(1));
        await CompleteAsync(await _mona.QuickAddOwnAsync(_project, "Just in time"));
        _workspace.Server.Clock.Advance(TimeSpan.FromDays(29));
        long late = await _mona.QuickAddOwnAsync(_project, "Late");
        await DueAsync(late, TODAY);
        await SubtaskAsync(late, _mona);
        await SubtaskAsync(late, _tariq);
        await _mona.QuickAddAsync(_project, "Nobody's");

        Assert.Equal(new MyNumbers(2, 1, 1, 0, 0), await Numbers(_mona).GetMineAsync(Ct));
        Assert.Equal(["Just in time"], await FoundAsync(_mona, NumberFilters.MyCompleted()));
        Assert.Equal(["Late"], await FoundAsync(_mona, NumberFilters.MyLate()));
    }

    [Fact]
    public async Task My_numbers_count_the_answers_I_owe_and_my_tasks_that_wait_on_others()
    {
        long reviewed = await _mona.QuickAddOwnAsync(_project, "Reviewed");
        await _mona.RequestApprovalAsync(reviewed, _tariq);
        long decided = await _mona.QuickAddOwnAsync(_project, "Decided");
        await AskAsync(decided);
        long both = await _tariq.QuickAddOwnAsync(_project, "Both ways");
        await _tariq.RequestApprovalAsync(both, _mona);

        Assert.Equal(new MyNumbers(2, 0, 0, 1, 2), await Numbers(_mona).GetMineAsync(Ct));
        Assert.Equal(new MyNumbers(1, 0, 0, 2, 1), await Numbers(_tariq).GetMineAsync(Ct));
        Assert.Equal(["Decided", "Reviewed"], await FoundAsync(_tariq, NumberFilters.OwedByMe()));
        Assert.Equal(["Decided", "Reviewed"], await FoundAsync(_mona, ReadyFilters.WaitingOnOthers()));
    }

    [Fact]
    public async Task A_Wizard_round_asked_of_me_is_an_answer_I_owe_until_I_finish_it()
    {
        long task = await _mona.QuickAddOwnAsync(_project, "Checkout");
        const string content = """{ "config": { "title": "Checkout" }, "questions": [{ "id": "hero", "section": "Look", "title": "Hero", "options": ["Blue", "Red"] }] }""";
        long round = await new AttachmentCalls(_workspace, _mona).UploadAsync(new AttachmentPlace { TaskId = task }, ("checkout.json", new ByteArrayContent(Encoding.UTF8.GetBytes(content))));
        await _workspace.Server.Api<IWizardRoundService>(_mona.Browser).ChangeAskedAsync(new WizardAskForm { AttachmentId = round, PersonIds = [_omar.Id] }, Ct);

        Assert.Equal(new MyNumbers(0, 0, 0, 1, 0), await Numbers(_omar).GetMineAsync(Ct));
        Assert.Equal(["Checkout"], await FoundAsync(_omar, NumberFilters.OwedByMe()));

        IWizardRoundService rounds = _workspace.Server.Api<IWizardRoundService>(_omar.Browser);
        await rounds.AnswerAsync(WizardAnswerForm.Of(round, new WizardReply("hero") { Choice = "Blue" }), Ct);
        await rounds.FinishAsync(round, Ct);

        Assert.Equal(0, (await Numbers(_omar).GetMineAsync(Ct)).OwedCount);
    }

    [Fact]
    public async Task A_team_has_the_tasks_assigned_through_it_wherever_they_sit_and_those_with_no_team_in_its_projects()
    {
        long elsewhere = await _mona.CreateProjectAsync("Winter release", _art);
        await _mona.QuickAddAsync(_project, "No team yet");
        long own = await _mona.QuickAddOwnAsync(_project, "Mine");
        await DueAsync(own, TODAY);
        await _mona.AssignTeamAsync(await _mona.QuickAddAsync(elsewhere, "Sent to Sales"), _sales);
        long reviewed = await _mona.QuickAddOwnAsync(elsewhere, "Reviewed");
        await _mona.RequestApprovalAsync(reviewed, _tariq);
        await _workspace.SetStatusDirectlyAsync(await _mona.QuickAddAsync(elsewhere, "Set by hand"), WorkStatus.AwaitingDecision);
        await CompleteAsync(await _mona.QuickAddOwnAsync(elsewhere, "Finished"));
        _workspace.Server.Clock.Advance(TimeSpan.FromDays(1));

        TeamNumbers[] expected =
        [
            new(_art, "Art", 4, 1, 1, 0, 2, 2),
            new(_print, "Print", 0, 0, 0, 0, 0, 0),
            new(_sales, "Sales", 1, 0, 0, 1, 0, 0),
        ];
        Assert.Equal(expected, await TeamsAsync(_mona, _sales, _art, _print));
        Assert.Equal(["Mine", "Reviewed"], await FoundAsync(_mona, NumberFilters.OpenOf(_art)));
        Assert.Equal(["Mine"], await FoundAsync(_mona, NumberFilters.LateOf(_art)));
        Assert.Equal(["Finished"], await FoundAsync(_mona, NumberFilters.CompletedOf(_art)));
        Assert.Equal(["Sent to Sales"], await FoundAsync(_mona, NumberFilters.InIntakeOf(_sales)));
        Assert.Equal(["Reviewed"], await FoundAsync(_mona, NumberFilters.UnderReviewOf(_art)));
    }

    [Fact]
    public async Task A_teams_numbers_are_the_same_for_everyone_and_count_private_work()
    {
        await _mona.QuickAddOwnAsync(_project, "Secret");

        TeamNumbers counted = Assert.Single(await TeamsAsync(_mona, _art));

        Assert.Equal((1, 1), (counted.OpenCount, counted.ActiveProjectCount));
        Assert.Equal(counted with { HasHiddenTasks = true, HasHiddenProjects = true }, Assert.Single(await TeamsAsync(_omar, _art)));
        Assert.Empty(await FoundAsync(_omar, NumberFilters.OpenOf(_art)));
    }

    [Fact]
    public async Task A_teams_numbers_tell_only_of_counted_private_work_their_reader_cannot_read()
    {
        Assert.Equal((false, true), Hidden(Assert.Single(await TeamsAsync(_omar, _art))));
        long spring = await _mona.CreateProjectAsync("Open to all", _art);
        await _mona.QuickAddOwnAsync(spring, "Public");
        long completed = await _mona.QuickAddOwnAsync(_project, "Secret");
        await CompleteAsync(completed);

        Assert.Equal((true, true), Hidden(Assert.Single(await TeamsAsync(_omar, _art))));
        Assert.Equal((false, false), Hidden(Assert.Single(await TeamsAsync(_mona, _art))));
        Assert.Equal((false, false), Hidden(Assert.Single(await TeamsAsync(_workspace.Admin, _art))));
        Assert.Equal((false, false), Hidden(Assert.Single(await TeamsAsync(_omar, _sales))));

        static (bool, bool) Hidden(TeamNumbers numbers) => (numbers.HasHiddenTasks, numbers.HasHiddenProjects);
    }

    [Fact]
    public async Task A_teams_subtask_counts_only_for_another_assignee_than_its_parents()
    {
        long parent = await _mona.QuickAddOwnAsync(_project, "Parent");
        await SubtaskAsync(parent, _mona);
        long others = await SubtaskAsync(parent, _tariq);
        await SubtaskAsync(others, _tariq);
        await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = parent, Name = "Nobody's" }, Ct);

        Assert.Equal(2, Assert.Single(await TeamsAsync(_mona, _art)).OpenCount);
    }

    [Fact]
    public async Task Active_projects_are_Delivery_projects_neither_completed_archived_nor_starting_later()
    {
        long started = await _mona.CreateProjectAsync("Started", _art);
        await StartAsync(started, TODAY);
        long later = await _mona.CreateProjectAsync("Later", _art);
        await StartAsync(later, TODAY.AddDays(1));
        await _mona.CreateBacklogAsync("Ideas", _art);
        long done = await _mona.CreateProjectAsync("Done", _art);
        await _workspace.Server.Api<IStatusUpdateService>(_mona.Browser).PostAsync(new NewStatusUpdateForm { ProjectId = done, Value = StatusUpdateValue.Complete, Title = "Shipped" }, Ct);
        long archived = await _mona.CreateProjectAsync("Put away", _art);
        await _mona.Projects.SetArchivedAsync(new ProjectArchiveForm { ProjectId = archived, IsArchived = true }, Ct);

        Assert.Equal(2, Assert.Single(await TeamsAsync(_mona, _art)).ActiveProjectCount);
        SearchResults found = await SearchAsync(_mona, NumberFilters.ActiveProjectsOf(_art));
        Assert.Superset(new HashSet<long> { started, _project }, found.Projects.Items.Select(project => project.Id).ToHashSet());
        Assert.DoesNotContain(found.Projects.Items, project => project.Id == later || project.Id == done || project.Kind == ProjectKind.Backlog);
    }

    [Fact]
    public async Task My_teams_are_those_I_am_more_than_a_guest_of_and_those_below_one_I_lead_or_dispatch_for()
    {
        TestWorkspace.Member guest = await _workspace.AddPersonToAsync("Sara Nasser", (_art, TeamRole.Guest));
        TestWorkspace.Member dispatcher = await _workspace.AddPersonToAsync("Huda Karim", (_art, TeamRole.Dispatcher));

        Assert.Equal(["Art"], await OwnAsync(_mona));
        Assert.Equal(["Art", "Print"], await OwnAsync(_tariq));
        Assert.Equal(["Art", "Print"], await OwnAsync(dispatcher));
        Assert.Empty(await OwnAsync(guest));
        Assert.Empty(await OwnAsync(_omar));
        Assert.Empty(await OwnAsync(_workspace.Admin));
        Assert.Empty(await TeamsAsync(_mona, TestWorkspace.UNKNOWN_ID));
    }

    private IWidgetNumbersService Numbers(TestWorkspace.Member member) => _workspace.Server.Api<IWidgetNumbersService>(member.Browser);

    private Task<IReadOnlyList<TeamNumbers>> TeamsAsync(TestWorkspace.Member member, params long[] teamIds) =>
        Numbers(member).GetTeamsAsync(new WidgetTeamsQuery { TeamIds = [.. teamIds] }, Ct);

    private async Task<IEnumerable<string>> OwnAsync(TestWorkspace.Member member) => (await Numbers(member).GetTeamsAsync(new WidgetTeamsQuery(), Ct)).Select(team => team.TeamName);

    private Task<SearchResults> SearchAsync(TestWorkspace.Member member, FilterGroup filter) =>
        _workspace.Server.Api<ISearchService>(member.Browser).SearchAsync(new SearchForm { Where = filter }, Ct);

    /// <summary>The names of the tasks Search lists by <paramref name="filter" />, in alphabetical order.</summary>
    private async Task<IEnumerable<string>> FoundAsync(TestWorkspace.Member member, FilterGroup filter) =>
        (await SearchAsync(member, filter)).Tasks.Items.Select(task => task.Name).Order(StringComparer.Ordinal);

    private Task CompleteAsync(long taskId) => _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = taskId, Status = WorkStatus.Done }, Ct);

    private Task DueAsync(long taskId, DateOnly date) => _mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(taskId, date), Ct);

    private Task StartAsync(long projectId, DateOnly date) => _mona.Projects.SetDatesAsync(new ProjectDatesForm { ProjectId = projectId, Start = new DateUpdate(date) }, Ct);

    private Task AskAsync(long taskId) => _mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = taskId, Question = "Which?", DeciderId = _tariq.Id }, Ct);

    private async Task<long> SubtaskAsync(long parentId, TestWorkspace.Member assignee)
    {
        long subtask = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = parentId, Name = "Part" }, Ct);
        await _tariq.AssignAsync(subtask, assignee.Id);
        return subtask;
    }
}
