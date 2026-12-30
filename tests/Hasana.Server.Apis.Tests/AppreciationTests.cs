using System.Collections.Concurrent;
using Hasana.Application.Activity;
using Hasana.Application.Agents;
using Hasana.Application.Appreciations;
using Hasana.Application.Deletion;
using Hasana.Application.Intake;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Server.Apis.Tests.Extensions;
using Hasana.Server.Client.LiveUpdates;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

public sealed class AppreciationTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _sara = null!;
    private TestWorkspace.Member _omar = null!;
    private TestWorkspace.Member _guest = null!;
    private long _art;
    private long _project;
    private long _task;

    /// <summary>Mona leads Art, Sara, a member, is the assignee of the done task, Huda is a Guest in Art, and Omar is in no team.</summary>
    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Lead));
        _sara = await _workspace.AddPersonToAsync("Sara Nasser", (_art, TeamRole.Member));
        _guest = await _workspace.AddPersonToAsync("Huda Karim", (_art, TeamRole.Guest));
        _omar = await _workspace.AddPersonAsync("Omar Haddad");
        _project = await _mona.CreateProjectAsync("Spring release", _art);
        _task = await _mona.QuickAddAsync(_project, "Sketch the hero");
        await _mona.AssignAsync(_task, _sara.Id);
        await SetStatusAsync(WorkStatus.Done);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Whoever_reads_a_done_task_gives_one_changes_it_and_takes_it_back()
    {
        await GiveAsync(_omar, Celebration.Trophy);
        await GiveAsync(_guest, Celebration.Flowers);
        await Service(_omar).ChangeAppreciationAsync(Form(Celebration.Balloons), Ct);

        AppreciationsView seen = await ReadAsync(_omar);
        Assert.Equal(
        [
            new AppreciationView(_omar.Id, "Omar Haddad", Celebration.Balloons, IsOwn: true, "Sara Nasser", IsForReader: false),
            new AppreciationView(_guest.Id, "Huda Karim", Celebration.Flowers, IsOwn: false, "Sara Nasser", IsForReader: false),
        ], seen.Given);
        Assert.True(seen.CanGive);

        await Service(_omar).TakeBackAppreciationAsync(_task, Ct);
        await Service(_omar).TakeBackAppreciationAsync(_task, Ct);

        Assert.Equal(["Huda Karim"], (await ReadAsync(_omar)).Given.Select(given => given.Name));
    }

    [Fact]
    public async Task A_task_without_an_assignee_is_appreciated_and_thanks_nobody()
    {
        long task = await _mona.QuickAddAsync(_project, "Ink");
        await SetStatusAsync(WorkStatus.Done, task);

        await GiveAsync(_mona, Form(Celebration.Confetti, task));

        AppreciationView given = Assert.Single((await ReadAsync(_omar, task)).Given);
        Assert.Equal((null, false), (given.ThankedName, given.IsForReader));
    }

    [Fact]
    public async Task The_assignee_sees_what_was_given_and_can_give_none()
    {
        await GiveAsync(_omar, Celebration.Trophy);

        AppreciationsView seen = await ReadAsync(_sara);

        Assert.False(seen.CanGive);
        Assert.True(Assert.Single(seen.Given).IsForReader);
        await RefusedAsync(Refusal.AppreciationByAssignee, () => GiveAsync(_sara, Celebration.Trophy));
        await RefusedAsync(Refusal.AppreciationByAssignee, () => Service(_sara).ChangeAppreciationAsync(Form(Celebration.Trophy), Ct));
    }

    [Fact]
    public async Task A_second_one_an_unknown_celebration_a_change_of_none_and_a_hidden_task_are_refused()
    {
        long secret = await _mona.CreateProjectAsync("Secret", (_art, ItemVisibility.Private));
        long hidden = await _mona.QuickAddAsync(secret, "Plan the launch");
        await SetStatusAsync(WorkStatus.Done, hidden);
        await GiveAsync(_omar, Celebration.Trophy);

        await RefusedAsync(Refusal.AlreadyAppreciated, () => GiveAsync(_omar, Celebration.Flowers));
        await RefusedAsync(Refusal.UnknownCelebration, () => GiveAsync(_guest, (Celebration)99));
        await RefusedAsync(Refusal.UnknownAppreciation, () => Service(_guest).ChangeAppreciationAsync(Form(Celebration.Flowers), Ct));
        await RefusedAsync(Refusal.UnknownTask, () => GiveAsync(_omar, Form(Celebration.Flowers, hidden)));
        await RefusedAsync(Refusal.UnknownTask, () => Service(_omar).TakeBackAppreciationAsync(hidden, Ct));
        Assert.Equal(Celebration.Trophy, Assert.Single((await ReadAsync(_omar)).Given).Celebration);
    }

    [Theory]
    [InlineData(WorkStatus.ToDo)]
    [InlineData(WorkStatus.InProgress)]
    [InlineData(WorkStatus.InReview)]
    [InlineData(WorkStatus.Rejected)]
    public async Task An_open_or_Rejected_task_takes_none(WorkStatus status)
    {
        await _workspace.SetStatusDirectlyAsync(_task, status);

        Assert.False((await ReadAsync(_omar)).CanGive);
        await RefusedAsync(Refusal.TaskNotAppreciable, () => GiveAsync(_omar, Celebration.Trophy));
    }

    [Fact]
    public async Task An_Approved_task_takes_one()
    {
        await _workspace.SetStatusDirectlyAsync(_task, WorkStatus.Approved);

        await GiveAsync(_omar, Celebration.Trophy);

        Assert.True((await ReadAsync(_guest)).CanGive);
    }

    [Fact]
    public async Task A_reopened_task_keeps_them_and_only_those_who_gave_one_change_it_or_take_it_back()
    {
        await GiveAsync(_omar, Celebration.Trophy);
        await SetStatusAsync(WorkStatus.ToDo);

        Assert.True((await ReadAsync(_omar)).CanGive);
        AppreciationsView others = await ReadAsync(_guest);
        Assert.False(others.CanGive);
        Assert.Single(others.Given);
        await RefusedAsync(Refusal.TaskNotAppreciable, () => GiveAsync(_guest, Celebration.Flowers));

        await Service(_omar).ChangeAppreciationAsync(Form(Celebration.GoldStar), Ct);
        Assert.Equal(Celebration.GoldStar, Assert.Single((await ReadAsync(_mona)).Given).Celebration);
        await Service(_omar).TakeBackAppreciationAsync(_task, Ct);
        await RefusedAsync(Refusal.TaskNotAppreciable, () => GiveAsync(_omar, Celebration.Trophy));
    }

    [Fact]
    public async Task Someone_who_becomes_the_assignee_keeps_theirs_and_may_only_take_it_back()
    {
        await GiveAsync(_mona, Celebration.Trophy);
        await SetStatusAsync(WorkStatus.ToDo);
        await _mona.AssignAsync(_task, _mona.Id);
        await SetStatusAsync(WorkStatus.Done);

        AppreciationsView seen = await ReadAsync(_mona);
        Assert.False(seen.CanGive);
        Assert.Equal(("Sara Nasser", true, false), (seen.Own!.ThankedName, seen.Own.IsOwn, seen.Own.IsForReader));
        await RefusedAsync(Refusal.AppreciationByAssignee, () => Service(_mona).ChangeAppreciationAsync(Form(Celebration.Flowers), Ct));

        await Service(_mona).TakeBackAppreciationAsync(_task, Ct);
        await RefusedAsync(Refusal.AppreciationByAssignee, () => GiveAsync(_mona, Celebration.Flowers));
        Assert.Empty((await ReadAsync(_mona)).Given);
    }

    [Fact]
    public async Task Two_given_at_once_by_one_person_leave_one()
    {
        ConcurrentBag<Exception?> ends = new();
        await _workspace.WhileHeldAsync($"SELECT 1 FROM tasks WHERE id = {_task} FOR UPDATE",
            async () => ends.Add(await Record.ExceptionAsync(() => GiveAsync(_omar, Celebration.Trophy))),
            async () => ends.Add(await Record.ExceptionAsync(() => GiveAsync(_omar, Celebration.Flowers))));

        Assert.Equal(Refusal.AlreadyAppreciated, Assert.IsType<RefusedException>(Assert.Single(ends, end => end is not null)).Reason);
        Assert.Single((await ReadAsync(_omar)).Given);
    }

    [Fact]
    public async Task A_Guest_gives_one_for_a_task_in_a_private_project_shared_with_them()
    {
        long shared = await _mona.CreateProjectAsync("Secret", (_art, ItemVisibility.Private));
        long task = await _mona.QuickAddAsync(shared, "Plan the launch");
        await SetStatusAsync(WorkStatus.Done, task);
        await RefusedAsync(Refusal.UnknownTask, () => GiveAsync(_guest, Form(Celebration.Flowers, task)));
        await _mona.Projects.AddMemberAsync(new ProjectMemberForm { ProjectId = shared, PersonId = _guest.Id }, Ct);

        await GiveAsync(_guest, Form(Celebration.Flowers, task));

        AppreciationView given = Assert.Single((await ReadAsync(_guest, task)).Given);
        Assert.Equal((_guest.Id, Celebration.Flowers, true), (given.PersonId, given.Celebration, given.IsOwn));
    }

    [Fact]
    public async Task A_deleted_task_keeps_them_for_when_it_is_restored()
    {
        await GiveAsync(_omar, Celebration.Trophy);
        AppreciationsView before = await ReadAsync(_guest);

        await _workspace.Server.Api<IDeletionService>(_mona.Browser).DeleteTaskAsync(_task, Ct);
        await RefusedAsync(Refusal.UnknownTask, () => GiveAsync(_guest, Celebration.Flowers));
        await _workspace.Server.Api<IDeletionService>(_workspace.Admin.Browser).RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Task, Id = _task }, Ct);

        Assert.Equal(before.Given, (await ReadAsync(_guest)).Given);
        Assert.Single(before.Given);
    }

    [Fact]
    public async Task Merging_a_duplicate_passes_none_on()
    {
        long duplicate = await _mona.QuickAddAsync(_project, "Sketch the hero again");
        await SetStatusAsync(WorkStatus.Done, duplicate);
        await GiveAsync(_omar, Form(Celebration.Trophy, duplicate));
        await SetStatusAsync(WorkStatus.ToDo, duplicate);
        await _mona.AssignTeamAsync(duplicate, _art);

        await _workspace.Server.Api<IIntakeService>(_mona.Browser).MergeAsync(new MergeDuplicateForm { TaskId = duplicate, OriginalId = _task }, Ct);

        Assert.Empty((await ReadAsync(_omar)).Given);
        Assert.Single((await ReadAsync(_omar, duplicate)).Given);
    }

    [Fact]
    public async Task The_next_copy_of_a_repeating_task_starts_with_none()
    {
        await GiveAsync(_omar, Celebration.Trophy);
        await SetStatusAsync(WorkStatus.ToDo);
        await _mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(_task, new DateOnly(2027, 6, 6)), Ct);
        await _mona.Tasks.ChangeRepeatAsync(new RepeatForm { TaskId = _task, Kind = RepeatKind.Weekly, Weekdays = [DayOfWeek.Sunday] }, Ct);

        await SetStatusAsync(WorkStatus.Done);

        long copy = (await _mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _project }, Ct)).Sections.SelectMany(section => section.Tasks).Single(task => task.Id != _task).Id;
        Assert.Empty((await ReadAsync(_omar, copy)).Given);
        Assert.Single((await ReadAsync(_omar)).Given);
    }

    [Fact]
    public async Task One_leaves_no_history_and_makes_no_Follower()
    {
        (int, int) before = await TracesAsync();

        await GiveAsync(_omar, Celebration.Trophy);
        await Service(_omar).ChangeAppreciationAsync(Form(Celebration.Flowers), Ct);
        await Service(_omar).TakeBackAppreciationAsync(_task, Ct);
        await GiveAsync(_omar, Celebration.Trophy);

        Assert.Equal(before, await TracesAsync());

        async Task<(int Activity, int Followers)> TracesAsync() =>
            ((await _workspace.Server.Api<ITaskActivityService>(_mona.Browser).GetActivityAsync(_task, Ct)).Count, (await _mona.Tasks.GetTaskAsync(_task, Ct)).Followers.Count);
    }

    [Fact]
    public async Task Giving_changing_and_taking_back_reach_the_open_task_and_not_the_project_listing_it()
    {
        ChangeSignal onTask = new();
        ChangeSignal onProject = new();
        IChangeFeed feed = _workspace.Server.ChangeFeed(_mona.Browser);
        await using IAsyncDisposable taskWatch = await feed.WatchAsync(new LiveItem(LiveItemKind.Task, _task), onTask.SignalAsync);
        await using IAsyncDisposable projectWatch = await feed.WatchAsync(new LiveItem(LiveItemKind.Project, _project), onProject.SignalAsync);

        await GiveAsync(_omar, Celebration.Trophy);
        await onTask.WaitAsync();
        await Service(_omar).ChangeAppreciationAsync(Form(Celebration.Flowers), Ct);
        await onTask.WaitAsync();
        await Service(_omar).TakeBackAppreciationAsync(_task, Ct);
        await onTask.WaitAsync();

        await onProject.AssertNoneAsync();
    }

    [Fact]
    public async Task An_agent_reads_who_gave_what_and_has_no_tool_that_gives_one()
    {
        long parent = await _mona.QuickAddAsync(_project, "Hero page");
        long subtask = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = parent, Name = "Ink" }, Ct);
        await SetStatusAsync(WorkStatus.Done, subtask);
        await GiveAsync(_omar, Celebration.Trophy);
        await GiveAsync(_mona, Celebration.HighFive);
        await GiveAsync(_omar, Form(Celebration.Flowers, subtask));
        await using McpClient agent = await _workspace.Server.Agents.OpenMcpAsync((await _workspace.Server.Agents.ConnectAsync(_sara.Browser)).AccessToken);

        AgentTask task = await agent.ReadAsync<AgentTask>("get_task", new { taskId = _task });
        AgentTask above = await agent.ReadAsync<AgentTask>("get_task", new { taskId = parent });
        AgentPage<AgentTaskRow>[] lists =
        [
            await agent.ReadAsync<AgentPage<AgentTaskRow>>("list_tasks", new { list = new { projectId = _project } }),
            await agent.ReadAsync<AgentPage<AgentTaskRow>>("list_tasks", new { list = new { projectId = _project, query = "sketch" } }),
            await agent.ReadAsync<AgentPage<AgentTaskRow>>("list_my_tasks", new { mine = new { } }),
        ];

        AgentAppreciation[] given = [new("Omar Haddad", Celebration.Trophy), new("Mona Al-Saud", Celebration.HighFive)];
        Assert.Equal(given, task.Appreciations);
        Assert.All(lists, list => Assert.Equal(given, list.Items.Single(row => row.Id == _task).Appreciations));
        Assert.Equal([new AgentAppreciation("Omar Haddad", Celebration.Flowers)], Assert.Single(above.Subtasks.Sections.SelectMany(section => section.Tasks)).Appreciations);
        Assert.DoesNotContain(await agent.ListToolsAsync(cancellationToken: Ct), tool => tool.Name.Contains("appreciat", StringComparison.OrdinalIgnoreCase));
    }

    private static Task RefusedAsync(Refusal reason, Func<Task> call) => TestWorkspace.AssertRefusedAsync(reason, call);

    private AppreciationForm Form(Celebration celebration, long? taskId = null) => new() { TaskId = taskId ?? _task, Celebration = celebration };

    private Task GiveAsync(TestWorkspace.Member member, Celebration celebration) => GiveAsync(member, Form(celebration));

    private Task GiveAsync(TestWorkspace.Member member, AppreciationForm form)
    {
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        return Service(member).GiveAppreciationAsync(form, Ct);
    }

    private async Task<AppreciationsView> ReadAsync(TestWorkspace.Member member, long? taskId = null) => (await member.Tasks.GetTaskAsync(taskId ?? _task, Ct)).Appreciations;

    private Task SetStatusAsync(WorkStatus status, long? taskId = null) => _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = taskId ?? _task, Status = status }, Ct);

    private IAppreciationService Service(TestWorkspace.Member member) => _workspace.Server.Api<IAppreciationService>(member.Browser);
}
