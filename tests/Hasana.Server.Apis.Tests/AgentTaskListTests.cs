using System.Globalization;
using Hasana.Application.Activity;
using Hasana.Application.Agents;
using Hasana.Application.Inbox;
using Hasana.Application.MyWork;
using Hasana.Application.Refusals;
using Hasana.Application.Decisions;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Inbox;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Hasana.Server.Apis.Tests;

/// <summary>The task tools of an agent given a list of tasks, driven through the MCP endpoint.</summary>
public sealed class AgentTaskListTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const string REFUSED = "Refused: SelectionRefused. Nothing was changed. Each task in the way, with its reason:";

    private static readonly DateOnly MONDAY = new(2026, 12, 14);
    private static readonly DateOnly TUESDAY = new(2026, 12, 15);
    private static readonly DateOnly WEDNESDAY = new(2026, 12, 16);
    private static readonly DateOnly THURSDAY = new(2026, 12, 17);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ArtTeamCast _cast = null!;
    private McpClient _agent = null!;
    private long _sketch;
    private long _ink;
    private long _paint;

    private TestWorkspace.Member Sami => _cast.Sami;

    private TestWorkspace.Member Mona => _cast.Mona;

    /// <summary>Sami's agent beside three tasks Mona asked for.</summary>
    public async ValueTask InitializeAsync()
    {
        _cast = await ArtTeamCast.StartAsync(postgres);
        _sketch = await Mona.QuickAddOwnAsync(_cast.ProjectId, "Sketch");
        _ink = await Mona.QuickAddOwnAsync(_cast.ProjectId, "Ink");
        _paint = await Mona.QuickAddOwnAsync(_cast.ProjectId, "Paint");
        _agent = await OpenAsync(Sami);
    }

    public async ValueTask DisposeAsync()
    {
        await _agent.DisposeAsync();
        await _cast.DisposeAsync();
    }

    [Fact]
    public async Task Every_task_is_completed_and_reopened_and_a_task_that_cannot_be_stops_all_by_name()
    {
        await _agent.CallOkAsync("set_completed", new { taskIds = new[] { _sketch, _ink }, isCompleted = true });
        Assert.Equal([WorkStatus.Done, WorkStatus.Done, WorkStatus.ToDo], await StatusesAsync());
        await _agent.CallOkAsync("set_completed", new { taskIds = new[] { _sketch, _ink, _paint }, isCompleted = false });
        Assert.Equal([WorkStatus.ToDo, WorkStatus.ToDo, WorkStatus.ToDo], await StatusesAsync());

        long secret = await Mona.QuickAddAsync(await Mona.CreateProjectAsync("Secret", (_cast.ArtId, ItemVisibility.Private)), "Zeppelin");
        await using McpClient omars = await OpenAsync(_cast.Omar);

        Assert.Equal($"{REFUSED}\n{_sketch} \"Sketch\": ProjectChangeNotAllowed\n{secret}: UnknownTask",
            await RefusedAsync(omars, ("set_completed", new { taskIds = new[] { _sketch, secret }, isCompleted = true })));
        Assert.Equal([WorkStatus.ToDo, WorkStatus.ToDo, WorkStatus.ToDo], await StatusesAsync());
    }

    [Fact]
    public async Task An_open_Decision_request_stops_completing_several_tasks_as_it_does_for_a_person()
    {
        await Mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = _ink, Question = "Which blue?", DeciderId = Sami.Id }, Ct);

        string refused = await RefusedAsync(_agent, ("set_completed", new { taskIds = new[] { _sketch, _ink }, isCompleted = true }));

        Assert.StartsWith($"{REFUSED}\n{_ink} \"Ink\": ", refused);
        Assert.Equal([WorkStatus.ToDo, WorkStatus.AwaitingDecision, WorkStatus.ToDo], await StatusesAsync());
    }

    [Fact]
    public async Task Dates_of_several_tasks_move_at_once_and_one_token_takes_them_and_the_shifts_back()
    {
        foreach ((long task, DateOnly due) in new[] { (_sketch, MONDAY), (_ink, TUESDAY), (_paint, WEDNESDAY) })
            await Mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(task, due), Ct);

        await _cast.Workspace.Server.Api<IDependencyService>(Mona.Browser)
            .SetDependencyAsync(new DependencyForm { TaskId = _paint, OtherTaskId = _ink, Direction = DependencyDirection.BlockedBy }, Ct);

        AgentDatesResult moved = await _agent.ReadAsync<AgentDatesResult>("change_dates",
            new { dates = new { taskIds = new[] { _sketch, _ink }, due = new { date = "2026-12-17" }, reasonText = "The brief grew" } });

        Assert.Equal((2, true, null), (moved.MovedCount, moved.IsPushedLater, moved.Due));
        Assert.Equal(_paint, Assert.Single(moved.Shifted).TaskId);
        Assert.Equal([THURSDAY, THURSDAY], (await DueDatesAsync())[..2]);

        await _agent.CallOkAsync("undo_date_change", new { undoToken = moved.UndoToken });
        Assert.Equal([MONDAY, TUESDAY, WEDNESDAY], await DueDatesAsync());
    }

    [Fact]
    public async Task The_Requester_is_told_of_every_date_moved_at_once_and_as_done_by_the_agent()
    {
        long launch = await _cast.Lina.CreateProjectAsync("Launch", _cast.StudioId);
        long[] asked = [await _cast.Lina.QuickAddAsync(launch, "Poster"), await _cast.Lina.QuickAddAsync(launch, "Banner")];
        foreach (long taskId in asked)
        {
            await _cast.Lina.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = taskId, TeamId = _cast.ArtId }, Ct);
            await Sami.AssignAsync(taskId, Mona.Id);
        }

        await _agent.CallOkAsync("change_dates", new { dates = new { taskIds = asked, due = new { date = "2026-12-17" } } });

        InboxItemView[] told = await ToldAsync(_cast.Lina, NoticeKind.DueDateChanged);
        Assert.Equal(asked.Select(id => (long?)id), told.Select(item => item.TaskId).Order());
        Assert.All(told, item => Assert.Equal("Sami Nasser[bot]", item.Actor.Name));
    }

    [Fact]
    public async Task The_token_of_several_tasks_stops_working_after_5_minutes()
    {
        AgentDatesResult moved = await _agent.ReadAsync<AgentDatesResult>("change_dates", new { dates = new { taskIds = new[] { _sketch, _ink }, due = new { date = "2026-12-17" } } });
        _cast.Workspace.Server.Clock.Advance(TimeSpan.FromMinutes(5) + TimeSpan.FromSeconds(1));

        await _agent.AssertRefusedAsync(Refusal.DateUndoExpired, ("undo_date_change", McpClientCalls.Args(new { undoToken = moved.UndoToken })));
        Assert.Equal([THURSDAY, THURSDAY, null], await DueDatesAsync());
    }

    [Fact]
    public async Task Several_tasks_get_one_assignee_section_tags_and_field_value_in_one_call()
    {
        long review = await new RuleCast(_cast).AddSectionAsync("Review");
        long size = await Mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = _cast.ProjectId, Name = "Size", Kind = CustomFieldKind.Dropdown, OptionNames = ["Small", "Large"] }, Ct);
        await _agent.CallOkAsync("update_task", new { update = new { taskId = _paint, addTags = new[] { "Urgent", "Late" } } });

        await _agent.CallOkAsync("update_task", new
        {
            update = new
            {
                taskIds = new[] { _paint, _sketch },
                assigneeId = _cast.Dina.Id,
                sectionId = review,
                addTags = new[] { "urgent" },
                removeTags = new[] { "late", "unheard" },
                fields = new object[] { new { fieldId = size, option = "large" } },
            },
        });

        foreach (long taskId in new[] { _paint, _sketch })
        {
            TaskDetail task = await TaskAsync(taskId);
            Assert.Equal((_cast.Dina.Id, review, "Urgent", "Large"),
                (task.Assignee!.Id, Assert.Single(task.Homes).SectionId!.Value, Assert.Single(task.Tags).Name, task.Fields.Single(field => field.FieldId == size).ReadAs(CultureInfo.InvariantCulture)));
            IReadOnlyList<ActivityView> history = await _cast.Workspace.Server.Api<ITaskActivityService>(Mona.Browser).GetActivityAsync(taskId, Ct);
            Assert.Contains(history, entry => entry.Kind == ActivityKind.Assigned && entry.Actor.Name == "Sami Nasser[bot]");
        }

        Assert.Equal((Mona.Id, 0), ((await TaskAsync(_ink)).Assignee!.Id, (await TaskAsync(_ink)).Tags.Count));
        InboxItemView[] told = await ToldAsync(_cast.Dina, NoticeKind.Assigned);
        Assert.Equal(["Sami Nasser[bot]", "Sami Nasser[bot]"], told.Select(item => item.Actor.Name));

        await _agent.CallOkAsync("update_task", new { update = new { taskIds = new[] { _paint, _sketch }, sectionId = 0 } });
        Assert.Equal([null, null], new[] { (await TaskAsync(_paint)).Homes[0].SectionId, (await TaskAsync(_sketch)).Homes[0].SectionId });
    }

    [Fact]
    public async Task A_refusal_of_any_part_changes_nothing_and_names_the_tasks_of_every_part()
    {
        long ideas = await Mona.CreateProjectAsync("Ideas", _cast.ArtId);
        long size = await Mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = _cast.ProjectId, Name = "Size", Kind = CustomFieldKind.Number }, Ct);
        long villain = await Mona.QuickAddOwnAsync(ideas, "Villain");
        await _agent.CallOkAsync("update_task", new { update = new { taskId = villain, addTags = new[] { "Mood" } } });

        string refused = await RefusedAsync(_agent, ("update_task",
            new { update = new { taskIds = new[] { _sketch, villain }, assigneeId = _cast.Dina.Id, addTags = new[] { "Mood" }, fields = new object[] { new { fieldId = size, number = 3 } } } }));

        Assert.Equal($"{REFUSED}\n{_sketch} \"Sketch\": TagNotOffered\n{villain} \"Villain\": FieldNotOnTask", refused);
        TaskDetail sketch = await TaskAsync(_sketch);
        Assert.Equal((Mona.Id, null), (sketch.Assignee!.Id, sketch.Fields.Single().Number));
        Assert.Equal(Mona.Id, (await TaskAsync(villain)).Assignee!.Id);
        Assert.Empty(await ToldAsync(_cast.Dina, NoticeKind.Assigned));
        Assert.Equal($"{REFUSED}\n{_sketch} \"Sketch\": TaskNotInProject\n{villain} \"Villain\": TaskNotInProject",
            await RefusedAsync(_agent, ("update_task", new { update = new { taskIds = new[] { _sketch, villain }, sectionId = 0 } })));
        Assert.Equal($"{REFUSED}\n{_sketch} \"Sketch\": FieldNotOnTask",
            await RefusedAsync(_agent, ("update_task", new { update = new { taskIds = new[] { _sketch }, fields = new object[] { new { fieldId = TestWorkspace.UNKNOWN_ID, number = 3 } } } })));
        await RefusedAsAsync(Refusal.UnknownTag, new { taskIds = new[] { _sketch, _ink }, addTags = new[] { "Unheard" } });
    }

    [Fact]
    public async Task A_person_outside_the_team_of_a_task_and_another_team_are_refused_by_task()
    {
        string[] lines = [$"{_sketch} \"Sketch\": ", $"{_ink} \"Ink\": "];
        await using McpClient linas = await OpenAsync(_cast.Lina);

        string outside = await RefusedAsync(linas, ("update_task", new { update = new { taskIds = new[] { _sketch, _ink }, assigneeId = _cast.Lina.Id } }));
        string handedOff = await RefusedAsync(linas, ("update_task", new { update = new { taskIds = new[] { _sketch, _ink }, teamId = _cast.StudioId } }));

        Assert.Equal($"{REFUSED}\n{string.Join('\n', lines.Select(line => line + Refusal.AssigneeNotInTeam))}", outside);
        Assert.Equal($"{REFUSED}\n{string.Join('\n', lines.Select(line => line + Refusal.AgentHandOffNotAllowed))}", handedOff);
        Assert.Equal((Mona.Id, "Art"), ((await TaskAsync(_sketch)).Assignee!.Id, (await TaskAsync(_sketch)).AssigneeTeam!.Name));
    }

    [Theory]
    [InlineData("sectionId")]
    [InlineData("addTags")]
    [InlineData("fields")]
    public async Task A_refused_choice_still_names_the_tasks_in_the_way_of_the_other_parts(string property)
    {
        long size = await Mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = _cast.ProjectId, Name = "Size", Kind = CustomFieldKind.Dropdown, OptionNames = ["Small"] }, Ct);
        (Refusal refusal, object choice) = property switch
        {
            "sectionId" => (Refusal.UnknownSection, (object)TestWorkspace.UNKNOWN_ID),
            "addTags" => (Refusal.UnknownTag, new[] { "Unheard" }),
            _ => (Refusal.InvalidFieldValue, new object[] { new { fieldId = size, option = "Huge" } }),
        };
        Dictionary<string, object> update = new() { ["taskIds"] = new[] { _sketch }, [property] = choice };
        await RefusedAsAsync(refusal, update);

        string refused = await RefusedAsync(_agent, ("update_task", new { update = new Dictionary<string, object>(update) { ["assigneeId"] = _cast.Lina.Id } }));

        Assert.Equal($"{REFUSED}\n{_sketch} \"Sketch\": AssigneeNotInTeam", refused);
    }

    [Fact]
    public async Task Each_task_takes_only_an_active_person_of_its_own_team_who_is_no_Guest()
    {
        TestWorkspace.Member rana = await _cast.Workspace.AddPersonToAsync("Rana Aziz", (_cast.ArtId, TeamRole.Member));
        long poster = await _cast.Lina.QuickAddOwnAsync(await _cast.Lina.CreateProjectAsync("Launch", _cast.StudioId), "Poster");
        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        db.TeamMemberships.Add(new TeamMembership { TeamId = _cast.StudioId, PersonId = rana.Id, Role = TeamRole.Guest });
        await db.SaveChangesAsync(Ct);
        await using McpClient linas = await OpenAsync(_cast.Lina);
        (string, object) assign = ("update_task", new { update = new { taskIds = new[] { _sketch, poster }, assigneeId = rana.Id } });

        Assert.Equal($"{REFUSED}\n{poster} \"Poster\": AssigneeNotInTeam", await RefusedAsync(linas, assign));

        await db.People.Where(person => person.Id == rana.Id).ExecuteUpdateAsync(set => set.SetProperty(person => person.DeactivatedAt, HasanaServer.START), Ct);
        Assert.Equal($"{REFUSED}\n{_sketch} \"Sketch\": AssigneeNotInTeam\n{poster} \"Poster\": AssigneeNotInTeam", await RefusedAsync(linas, assign));
    }

    [Fact]
    public async Task A_task_that_leaves_the_project_while_a_list_waits_to_move_there_refuses_the_list()
    {
        long review = await new RuleCast(_cast).AddSectionAsync("Review");
        await Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = _sketch, ProjectId = await Mona.CreateProjectAsync("Ideas", _cast.ArtId) }, Ct);
        string answer = string.Empty;

        (Refusal? leaving, _) = await _cast.Workspace.Server.InTurnAsync($"SELECT 1 FROM projects WHERE id = {_cast.ProjectId} FOR UPDATE", (
            () => Mona.Homes.RemoveHomeAsync(new RemoveHomeForm { TaskId = _sketch, ProjectId = _cast.ProjectId }, Ct),
            async () => answer = await RefusedAsync(_agent, ("update_task", new { update = new { taskIds = new[] { _sketch, _ink }, sectionId = review } }))));

        Assert.Null(leaving);
        Assert.Equal($"{REFUSED}\n{_sketch} \"Sketch\": TaskNotInProject", answer);
        Assert.Null(Assert.Single((await TaskAsync(_ink)).Homes).SectionId);
    }

    [Fact]
    public async Task A_task_assigned_by_someone_else_while_a_list_waits_for_it_is_left_as_it_is()
    {
        (Refusal?, Refusal?) refused = await _cast.Workspace.Server.InTurnAsync($"SELECT 1 FROM tasks WHERE id = {_sketch} FOR UPDATE", (
            () => Mona.AssignAsync(_sketch, _cast.Dina.Id),
            () => _agent.CallOkAsync("update_task", new { update = new { taskIds = new[] { _sketch, _ink }, assigneeId = _cast.Dina.Id } })));

        Assert.Equal((null, null), refused);
        Assert.Equal(["Mona Al-Saud"], await AssignersToDinaAsync(_sketch));
        Assert.Equal(["Sami Nasser[bot]"], await AssignersToDinaAsync(_ink));
    }

    [Fact]
    public async Task My_Tasks_sections_are_not_reached()
    {
        IMyWorkService mine = _cast.Workspace.Server.Api<IMyWorkService>(Sami.Browser);
        await _agent.CallOkAsync("update_task", new { update = new { taskIds = new[] { _sketch, _ink }, assigneeId = Sami.Id } });
        long later = await mine.AddSectionAsync(new NewMyTaskSectionForm { Name = "Later" }, Ct);

        await RefusedAsAsync(Refusal.UnknownSection, new { taskIds = new[] { _sketch, _ink }, sectionId = later });
    }

    [Theory]
    [InlineData("name")]
    [InlineData("description")]
    [InlineData("isMilestone")]
    [InlineData("repeat")]
    [InlineData("addRelatedTaskIds")]
    [InlineData("removeRelatedLinkIds")]
    public async Task What_a_Selection_never_takes_is_refused_for_a_list(string property)
    {
        object value = property switch
        {
            "isMilestone" => true,
            "repeat" => new { },
            "addRelatedTaskIds" or "removeRelatedLinkIds" => new[] { _paint },
            _ => "New",
        };

        await RefusedAsAsync(Refusal.AgentChangeForOneTaskOnly, new Dictionary<string, object> { ["taskIds"] = new[] { _sketch, _ink }, [property] = value });
    }

    [Fact]
    public async Task A_call_names_one_task_or_a_list_and_one_task_is_answered_as_before()
    {
        foreach (object target in new object[] { new { }, new { taskId = _sketch, taskIds = new[] { _ink } }, new { taskIds = Array.Empty<long>() } })
        {
            Dictionary<string, object?> named = McpClientCalls.Args(target);
            await _agent.AssertRefusedAsync(Refusal.AgentTasksUnclear, ("update_task", McpClientCalls.Args(new { update = target })));
            await _agent.AssertRefusedAsync(Refusal.AgentTasksUnclear, ("change_dates", McpClientCalls.Args(new { dates = target })));
            await _agent.AssertRefusedAsync(Refusal.AgentTasksUnclear, ("set_completed", new Dictionary<string, object?>(named) { ["isCompleted"] = true }));
        }

        CallToolResult one = await _agent.CallToolAsync("change_dates", McpClientCalls.Args(new { dates = new { taskId = _sketch, due = new { date = "2026-12-17" } } }), cancellationToken: Ct);
        Assert.Equal(["didStopRepeat", "due", "isMilestone", "isPushedLater", "kept", "shifted", "start", "undoExpiresAt", "undoToken"],
            one.StructuredContent!.Value.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal));
    }

    private static async Task<string> RefusedAsync(McpClient agent, (string Tool, object Arguments) call)
    {
        CallToolResult refused = await agent.CallToolAsync(call.Tool, McpClientCalls.Args(call.Arguments), cancellationToken: Ct);
        Assert.True(refused.IsError);
        return string.Concat(refused.Content.OfType<TextContentBlock>().Select(block => block.Text));
    }

    private Task RefusedAsAsync(Refusal expected, object update) => _agent.AssertRefusedAsync(expected, ("update_task", McpClientCalls.Args(new { update })));

    private async Task<McpClient> OpenAsync(TestWorkspace.Member member) =>
        await _cast.Workspace.Server.Agents.OpenMcpAsync((await _cast.Workspace.Server.Agents.ConnectAsync(member.Browser)).AccessToken);

    private async Task<string[]> AssignersToDinaAsync(long taskId)
    {
        IReadOnlyList<ActivityView> history = await _cast.Workspace.Server.Api<ITaskActivityService>(Mona.Browser).GetActivityAsync(taskId, Ct);
        return history.Where(entry => entry.Kind == ActivityKind.Assigned && entry.Target?.Id == _cast.Dina.Id).Select(entry => entry.Actor.Name).ToArray();
    }

    private Task<TaskDetail> TaskAsync(long taskId) => Mona.Tasks.GetTaskAsync(taskId, Ct);

    private async Task<WorkStatus[]> StatusesAsync() => [(await TaskAsync(_sketch)).Status, (await TaskAsync(_ink)).Status, (await TaskAsync(_paint)).Status];

    private async Task<DateOnly?[]> DueDatesAsync() => [(await TaskAsync(_sketch)).DueDate, (await TaskAsync(_ink)).DueDate, (await TaskAsync(_paint)).DueDate];

    private async Task<InboxItemView[]> ToldAsync(TestWorkspace.Member member, NoticeKind kind)
    {
        List<InboxItemView> items = [];
        foreach (InboxQueue queue in Enum.GetValues<InboxQueue>())
            items.AddRange(await _cast.Workspace.Server.Api<IInboxService>(member.Browser).GetItemsAsync(queue, Ct));

        return items.Where(item => item.Kind == kind).ToArray();
    }
}
