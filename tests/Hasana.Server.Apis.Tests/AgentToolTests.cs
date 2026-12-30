using System.Text.Json;
using Hasana.Application.Activity;
using Hasana.Domain.Activity;
using Hasana.Application.Agents;
using Hasana.Application.Attachments;
using Hasana.Application.Comments;
using Hasana.Application.Inbox;
using Hasana.Application.Projects;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Domain.Agents;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

/// <summary>The tools an agent does its daily work with, driven through the MCP endpoint under both access levels.</summary>
public sealed class AgentToolTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const string SECRET_TASK = "Zeppelin launch";
    private const string PRIVATE_TASK_WORDS = "Private task";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _huda = null!;
    private TestWorkspace.Member _omar = null!;
    private long _art;
    private long _air;
    private long _project;
    private long _task;
    private long _secretTask;

    /// <summary>Mona leads Art and Air and reads everything; Huda is in Art; Omar is in no team and follows the task.</summary>
    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAloneAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _air = await _workspace.CreateTeamAsync("Air");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Lead));
        _huda = await _workspace.AddPersonToAsync("Huda Nasser", (_art, TeamRole.Member));
        _omar = await _workspace.AddPersonAsync("Omar Haddad");
        await using (HasanaDbContext db = _workspace.OpenDatabase())
        {
            db.TeamMemberships.Add(new TeamMembership { TeamId = _air, PersonId = _mona.Id, Role = TeamRole.Lead });
            await db.SaveChangesAsync(Ct);
        }

        _project = await _mona.CreateProjectAsync("Spring release", _art);
        _task = await _mona.QuickAddAsync(_project, "Sketch the hero");
        long secretProject = await _mona.CreateProjectAsync("Zeppelin programme", (_air, ItemVisibility.Private));
        _secretTask = await _mona.QuickAddAsync(secretProject, SECRET_TASK);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_connection_that_may_only_read_reads_and_is_refused_every_tool_that_changes()
    {
        await using McpClient reader = await OpenAsync(_mona, AgentAccess.ReadOnly);
        Dictionary<string, object?>[] changes =
        [
            Named("create_task", new { task = new { projectId = _project, name = "New" } }),
            Named("create_subtasks", new { subtasks = new { parentId = _task, names = new[] { "One" } } }),
            Named("move_subtask", new { move = new { subtaskId = _task } }),
            Named("update_task", new { update = new { taskId = _task, name = "Renamed" } }),
            Named("update_project", new { update = new { projectId = _project, description = "New" } }),
            Named("post_status_update", new { statusUpdate = new { projectId = _project, value = "OnTrack", title = "Week" } }),
            Named("edit_status_update", new { statusUpdate = new { statusUpdateId = 1, title = "Week" } }),
            Named("delete_status_update", new { statusUpdateId = 1 }),
            Named("set_project_completed", new { projectId = _project, isCompleted = false }),
            Named("change_dates", new { dates = new { taskId = _task, due = new { date = "2027-01-15" } } }),
            Named("undo_date_change", new { undoToken = Guid.NewGuid() }),
            Named("set_completed", new { taskId = _task, isCompleted = true }),
            Named("add_comment", new { comment = new { taskId = _task, body = "Hello" } }),
            Named("add_attachments", new { attachments = new { taskId = _task, links = new[] { new { url = "https://example.com" } } } }),
            Named("add_wizard_round", new { round = new { taskId = _task, name = "round.json", content = "{}" } }),
            Named("answer_wizard_round", new { answers = new { attachmentId = 1, shouldFinish = true } }),
        ];

        foreach (Dictionary<string, object?> change in changes)
        {
            CallToolResult refused = await reader.CallToolAsync((string)change["tool"]!, (Dictionary<string, object?>)change["args"]!, cancellationToken: Ct);
            Assert.True(refused.IsError);
            Assert.Equal("Refused: AgentIsReadOnly.", McpClientCalls.CodesOf(refused));
        }

        AgentTask task = await reader.ReadAsync<AgentTask>("get_task", new { taskId = _task });
        Assert.Equal("Sketch the hero", task.Name);
        Assert.Equal("Sketch the hero", (await reader.ReadAsync<AgentPage<AgentTaskRow>>("list_tasks", new { list = new { projectId = _project } })).Items.Single().Name);
        Assert.Equal("Sketch the hero", (await reader.ReadAsync<AgentSearchResults>("search", new { search = new { query = "hero" } })).Tasks.Items.Single().Name);
        Assert.Empty((await reader.ReadAsync<AgentPage<AgentTaskRow>>("list_my_tasks", new { mine = new { } })).Items);
        Assert.Equal("Sketch the hero", (await _mona.Tasks.GetTaskAsync(_task, Ct)).Name);
        Assert.Empty(await Comments(_mona).GetCommentsAsync(_task, Ct));
    }

    [Fact]
    public async Task The_start_date_is_given_on_create_task_and_read_by_get_task_and_the_lists()
    {
        await using McpClient agent = await OpenAsync(_mona);

        long created = (await agent.ReadAsync<CreatedItem>("create_task", new
        {
            task = new { projectId = _project, name = "Plan the shoot", dueDate = "2027-01-15", startDate = "2027-01-10" },
        })).Id;

        AgentTask read = await agent.ReadAsync<AgentTask>("get_task", new { taskId = created });
        AgentPage<AgentTaskRow> listed = await agent.ReadAsync<AgentPage<AgentTaskRow>>("list_tasks", new { list = new { projectId = _project } });
        AgentPage<AgentTaskRow> searched = await agent.ReadAsync<AgentPage<AgentTaskRow>>("list_tasks", new { list = new { query = "shoot" } });
        Assert.Equal((new DateOnly(2027, 1, 10), new DateOnly(2027, 1, 15)), (read.StartDate, read.DueDate));
        Assert.Equal(new DateOnly(2027, 1, 10), listed.Items.Single(row => row.Id == created).StartDate);
        Assert.Equal(new DateOnly(2027, 1, 10), searched.Items.Single().StartDate);

        await _mona.AssignAsync(created, _mona.Id);
        Assert.Equal(new DateOnly(2027, 1, 10), (await agent.ReadAsync<AgentPage<AgentTaskRow>>("list_my_tasks", new { mine = new { } })).Items.Single(row => row.Id == created).StartDate);
    }

    [Fact]
    public async Task Related_tasks_are_read_by_get_task_and_changed_by_update_task_as_the_person_could()
    {
        long other = await _mona.QuickAddAsync(_project, "Rig the cape");
        await using McpClient lead = await OpenAsync(_mona);
        await using McpClient member = await OpenAsync(_huda);
        await lead.CallOkAsync("update_task", new { update = new { taskId = _task, addRelatedTaskIds = new[] { other, _secretTask } } });

        AgentRelatedTasks seenByMember = (await member.ReadAsync<AgentTask>("get_task", new { taskId = _task })).RelatedTasks;
        AgentRelatedTasks seenByLead = (await lead.ReadAsync<AgentTask>("get_task", new { taskId = other })).RelatedTasks;

        Assert.Equal((0, 1), (seenByMember.CompletedCount, seenByMember.ReadableCount));
        Assert.Equal(("Rig the cape", false), (seenByMember.Items[0].Name, seenByMember.Items[0].IsPrivate));
        Assert.Equal((null, true, null, null), (seenByMember.Items[1].Name, seenByMember.Items[1].IsPrivate, seenByMember.Items[1].Status, seenByMember.Items[1].Id));
        Assert.Equal([_task], seenByLead.Items.Select(item => item.Id!.Value));
        CallToolResult refused = await member.CallToolAsync("update_task", Args(new { update = new { taskId = _task, addRelatedTaskIds = new[] { _secretTask } } }), cancellationToken: Ct);
        Assert.Equal("Refused: UnknownTask.", McpClientCalls.CodesOf(refused));

        await member.CallOkAsync("update_task", new { update = new { taskId = _task, removeRelatedLinkIds = seenByMember.Items.Select(item => item.LinkId).ToArray() } });
        Assert.Empty((await lead.ReadAsync<AgentTask>("get_task", new { taskId = _task })).RelatedTasks.Items);
        Assert.Empty((await lead.ReadAsync<AgentTask>("get_task", new { taskId = _secretTask })).RelatedTasks.Items);
    }

    [Fact]
    public async Task A_Repeat_is_given_on_create_task_read_by_get_task_and_changed_or_stopped_by_update_task()
    {
        await using McpClient agent = await OpenAsync(_mona);
        long created = (await agent.ReadAsync<CreatedItem>("create_task", new
        {
            task = new { projectId = _project, name = "Water the plants", dueDate = "2027-01-15", repeat = new { kind = "Weekly", weekdays = new[] { "Friday" } } },
        })).Id;

        AgentRepeat? set = (await agent.ReadAsync<AgentTask>("get_task", new { taskId = created })).Repeat;
        Assert.Equal((RepeatKind.Weekly, new DateOnly(2027, 1, 15)), (set!.Kind, set.ScheduledDate));
        Assert.Equal([DayOfWeek.Friday], set.Weekdays);

        await agent.CallOkAsync("update_task", new { update = new { taskId = created, repeat = new { kind = "Monthly", interval = 2 } } });
        AgentRepeat? changed = (await agent.ReadAsync<AgentTask>("get_task", new { taskId = created })).Repeat;
        Assert.Equal((RepeatKind.Monthly, 2), (changed!.Kind, changed.Interval));

        await agent.CallOkAsync("update_task", new { update = new { taskId = created, repeat = new { } } });
        Assert.Null((await agent.ReadAsync<AgentTask>("get_task", new { taskId = created })).Repeat);
    }

    [Fact]
    public async Task A_create_task_whose_Repeat_is_refused_creates_no_task_and_clearing_the_Due_date_by_change_dates_stops_the_Repeat()
    {
        await using McpClient agent = await OpenAsync(_mona);

        CallToolResult refused = await agent.CallToolAsync("create_task", Args(new { task = new { projectId = _project, name = "Water the ferns", repeat = new { kind = "Weekly", weekdays = new[] { "Friday" } } } }), cancellationToken: Ct);

        Assert.True(refused.IsError);
        Assert.Equal("Refused: RepeatNeedsDueDate.", McpClientCalls.CodesOf(refused));
        Assert.Empty((await agent.ReadAsync<AgentPage<AgentTaskRow>>("list_tasks", new { list = new { query = "ferns" } })).Items);

        long created = (await agent.ReadAsync<CreatedItem>("create_task", new { task = new { projectId = _project, name = "Water the ferns", dueDate = "2027-01-15", repeat = new { kind = "WorkingDays" } } })).Id;
        await agent.CallOkAsync("change_dates", new { dates = new { taskId = created, due = new { } } });
        Assert.Null((await agent.ReadAsync<AgentTask>("get_task", new { taskId = created })).Repeat);
    }

    [Fact]
    public async Task A_connection_that_may_change_does_the_days_work_as_its_person()
    {
        await using McpClient agent = await OpenAsync(_huda);
        await _mona.AssignAsync(_task, _huda.Id);

        long created = (await agent.ReadAsync<CreatedItem>("create_task", new
        {
            task = new
            {
                projectId = _project,
                name = "Paint the sky",
                description = $"For [Omar](hasana:person/{_omar.Id}) to see.",
                links = new[] { new { url = "https://example.com/brief", name = "Brief" } },
            },
        })).Id;
        long commentId = (await agent.ReadAsync<CreatedItem>("add_comment", new { comment = new { taskId = created, body = "Started." } })).Id;
        await agent.CallOkAsync("update_task", new { update = new { taskId = created, name = "Paint the dawn sky" } });
        await _mona.AssignAsync(created, _huda.Id);
        await agent.CallOkAsync("change_dates", new { dates = new { taskId = created, due = new { date = "2027-01-15" } } });
        await agent.CallOkAsync("set_completed", new { taskId = created, isCompleted = true });

        TaskDetail detail = await _huda.Tasks.GetTaskAsync(created, Ct);
        Assert.Equal(("Paint the dawn sky", WorkStatus.Done, new DateOnly(2027, 1, 15)), (detail.Name, detail.Status, detail.DueDate));
        Assert.Contains(detail.Attachments!, attachment => attachment.Url == "https://example.com/brief");
        Assert.Contains(detail.Followers, follower => follower.Id == _omar.Id);
        CommentView comment = Assert.Single(await Comments(_huda).GetCommentsAsync(created, Ct));
        Assert.Equal(commentId, comment.Id);
        Assert.Equal("Huda Nasser[bot]", comment.Author.Name);
        AgentTask read = await agent.ReadAsync<AgentTask>("get_task", new { taskId = created });
        Assert.Contains($"[@Omar Haddad](hasana:person/{_omar.Id})", read.Description);
        Assert.Equal("Started.", Assert.Single(read.Comments.Items).Body);

        await agent.CallOkAsync("set_completed", new { taskId = created, isCompleted = false });

        Assert.Equal(WorkStatus.ToDo, (await _huda.Tasks.GetTaskAsync(created, Ct)).Status);
    }

    [Fact]
    public async Task An_agent_reads_a_project_and_changes_its_Overview_text_as_its_person_could()
    {
        await using McpClient agent = await OpenAsync(_mona);

        AgentProject first = await agent.ReadAsync<AgentProject>("get_project", new { projectId = _project });
        await agent.CallOkAsync("update_project", new { update = new { projectId = _project, description = $"For [Omar](hasana:person/{_omar.Id})." } });
        AgentProject read = await agent.ReadAsync<AgentProject>("get_project", new { projectId = _project });

        Assert.Equal(("Spring release", "Art", ItemVisibility.Public, string.Empty, true), (first.Name, first.TeamName, first.Visibility, first.Description, first.CanEdit));
        Assert.Equal((StatusCadence.EveryTwoWeeks, false), (first.StatusCadence, first.IsStatusLate));
        Assert.Contains($"[@Omar Haddad](hasana:person/{_omar.Id})", read.Description);
        Assert.Equal(1, await _workspace.ToldAsync(_omar, NoticeKind.MentionedInProject));
        ProjectActivityView entry = Assert.Single((await _workspace.Server.Api<IProjectOverviewService>(_mona.Browser).GetOverviewAsync(_project, Ct)).Activity, item => item.Kind == ProjectActivityKind.DescriptionChanged);
        Assert.Equal("Mona Al-Saud[bot]", entry.Actor.Name);
    }

    [Fact]
    public async Task An_agent_reads_a_reopened_project_as_one_without_a_status_beside_the_Complete_update_it_posted()
    {
        await _workspace.Server.Api<IStatusUpdateService>(_mona.Browser).PostAsync(new NewStatusUpdateForm { ProjectId = _project, Value = StatusUpdateValue.Complete, Title = "Shipped" }, Ct);
        await using McpClient agent = await OpenAsync(_mona);
        AgentProject completed = await agent.ReadAsync<AgentProject>("get_project", new { projectId = _project });

        await _mona.Projects.SetCompletedAsync(new ProjectCompletionForm { ProjectId = _project, IsCompleted = false }, Ct);
        AgentProject reopened = await agent.ReadAsync<AgentProject>("get_project", new { projectId = _project });

        Assert.Equal((StatusUpdateValue.Complete, false), (completed.Status, completed.HasNoStatusSinceReopening));
        Assert.Equal((null, true), (reopened.Status, reopened.HasNoStatusSinceReopening));
        Assert.Equal(StatusUpdateValue.Complete, reopened.LatestStatusUpdate!.Summary.Value);
    }

    [Fact]
    public async Task An_agent_reads_and_names_the_Project_owner_and_leaves_the_text_as_it_was()
    {
        await using McpClient agent = await OpenAsync(_mona);
        AgentProject first = await agent.ReadAsync<AgentProject>("get_project", new { projectId = _project });

        await agent.CallOkAsync("update_project", new { update = new { projectId = _project, ownerId = 0 } });
        AgentProject cleared = await agent.ReadAsync<AgentProject>("get_project", new { projectId = _project });
        await agent.CallOkAsync("update_project", new { update = new { projectId = _project, ownerId = _mona.Id } });
        AgentProject named = await agent.ReadAsync<AgentProject>("get_project", new { projectId = _project });

        Assert.Equal((_mona.Id, null, _mona.Id), (first.Owner!.Id, cleared.Owner?.Id, named.Owner!.Id));
        Assert.Equal(first.Description, named.Description);
    }

    [Fact]
    public async Task An_agent_reads_and_moves_a_Delivery_project_s_dates_and_a_start_after_the_Target_finish_fails_with_its_reason()
    {
        DateOnly today = DateOnly.FromDateTime(_workspace.Server.Clock.GetUtcNow().UtcDateTime);
        await using McpClient agent = await OpenAsync(_mona);
        AgentProject first = await agent.ReadAsync<AgentProject>("get_project", new { projectId = _project });

        await agent.CallOkAsync("update_project", new { update = new { projectId = _project, start = new { date = today.AddDays(-20) }, targetFinish = new { date = today.AddDays(-10) } } });
        await agent.CallOkAsync("update_project", new { update = new { projectId = _project, targetFinish = new { date = today.AddDays(30) } } });
        AgentProject moved = await agent.ReadAsync<AgentProject>("get_project", new { projectId = _project });
        await agent.CallOkAsync("update_project", new { update = new { projectId = _project, targetFinish = new { date = today.AddDays(-2) } } });
        AgentProject late = await agent.ReadAsync<AgentProject>("get_project", new { projectId = _project });
        CallToolResult refused = await agent.CallToolAsync("update_project", Args(new { update = new { projectId = _project, start = new { date = today } } }), cancellationToken: Ct);
        long backlog = await _mona.CreateBacklogAsync("Chores", _art);

        Assert.Equal(ProjectDates.None, first.Dates);
        Assert.Equal(new ProjectDates(today.AddDays(-20), today.AddDays(30), today.AddDays(-10), IsLate: false), moved.Dates);
        Assert.True(moved.Dates!.IsMoved);
        Assert.True(late.Dates!.IsLate);
        Assert.True(refused.IsError);
        Assert.Equal("Refused: ProjectStartAfterTargetFinish.", McpClientCalls.CodesOf(refused));
        Assert.Null((await agent.ReadAsync<AgentProject>("get_project", new { projectId = backlog })).Dates);
    }

    [Fact]
    public async Task Completing_a_task_a_review_closed_fails_with_the_status_rule_and_changes_nothing()
    {
        await _workspace.ApproveAsync(_task, (_mona, _huda));
        await using McpClient agent = await OpenAsync(_mona);

        CallToolResult refused = await agent.CallToolAsync("set_completed", Named("set_completed", new { taskId = _task, isCompleted = false })["args"] as Dictionary<string, object?>, cancellationToken: Ct);

        Assert.True(refused.IsError);
        Assert.Equal("Refused: ClosedByReviewNotReopened.", McpClientCalls.CodesOf(refused));
        Assert.Equal(WorkStatus.Approved, (await _mona.Tasks.GetTaskAsync(_task, Ct)).Status);
    }

    [Fact]
    public async Task A_forbidden_action_fails_with_its_reason_and_changes_nothing()
    {
        await using McpClient agent = await OpenAsync(_omar);
        await Mention(_omar);

        CallToolResult refused = await agent.CallToolAsync("update_task", Named("update_task", new { update = new { taskId = _task, name = "Mine now" } })["args"] as Dictionary<string, object?>, cancellationToken: Ct);

        Assert.True(refused.IsError);
        Assert.Equal("Refused: ProjectChangeNotAllowed.", McpClientCalls.CodesOf(refused));
        Assert.Equal("Sketch the hero", (await _mona.Tasks.GetTaskAsync(_task, Ct)).Name);
    }

    [Fact]
    public async Task A_comment_without_an_author_is_told_to_an_agent_as_a_former_Asana_users()
    {
        await Comments(_mona).AddCommentAsync(new NewCommentForm { TaskId = _task, Body = "Ship it" }, Ct);
        await using (HasanaDbContext db = _workspace.OpenDatabase())
            await db.Comments.Where(comment => comment.TaskId == _task).ExecuteUpdateAsync(rows => rows.SetProperty(comment => comment.AuthorId, (long?)null), Ct);

        await using McpClient agent = await OpenAsync(_mona);

        AgentComment read = Assert.Single((await agent.ReadAsync<AgentTask>("get_task", new { taskId = _task })).Comments.Items);
        Assert.Equal(("Former Asana user", "Ship it"), (read.Author, read.Body));
    }

    [Fact]
    public async Task Descriptions_and_comments_name_a_private_mention_as_the_person_may_read_it_now()
    {
        string secret = $"[{SECRET_TASK}](hasana:task/{_secretTask}) and [Omar](hasana:person/{_omar.Id})";
        await _mona.DescribeAsync(_task, secret);
        await Comments(_mona).AddCommentAsync(new NewCommentForm { TaskId = _task, Body = secret }, Ct);
        await _mona.AssignAsync(_task, _huda.Id);
        await using McpClient editor = await OpenAsync(_huda);
        await using McpClient follower = await OpenAsync(_omar);

        AgentTask asEditor = await editor.ReadAsync<AgentTask>("get_task", new { taskId = _task });
        AgentTask asFollower = await follower.ReadAsync<AgentTask>("get_task", new { taskId = _task });

        Assert.Equal($"[{PRIVATE_TASK_WORDS}](hasana:task/{_secretTask}) and [@Omar Haddad](hasana:person/{_omar.Id})", asEditor.Description);
        Assert.Equal(asEditor.Description, Assert.Single(asEditor.Comments.Items).Body);
        Assert.False(asFollower.CanEdit);
        foreach (string text in new[] { asFollower.Description, Assert.Single(asFollower.Comments.Items).Body })
        {
            Assert.Equal($"{PRIVATE_TASK_WORDS} and [@Omar Haddad](hasana:person/{_omar.Id})", text);
            Assert.DoesNotContain(SECRET_TASK, text);
            Assert.DoesNotContain($"task/{_secretTask}", text);
        }

        await _mona.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = _secretTask, PersonId = _huda.Id }, Ct);
        AgentTask nowReadable = await editor.ReadAsync<AgentTask>("get_task", new { taskId = _task });
        Assert.Contains($"[#{_secretTask} {SECRET_TASK}](hasana:task/{_secretTask})", nowReadable.Description);
    }

    [Fact]
    public async Task Subtasks_are_created_in_the_order_sent_and_inserted_and_moved_where_the_agent_says()
    {
        await using McpClient agent = await OpenAsync(_mona);
        long section = await _mona.SubtaskSections.AddSectionAsync(new NewSubtaskSectionForm { TaskId = _task, Name = "Sketches" }, Ct);

        long[] first = (await agent.ReadAsync<CreatedSubtasks>("create_subtasks", new { subtasks = new { parentId = _task, names = new[] { "B", "C" } } })).Ids.ToArray();
        long[] atStart = (await agent.ReadAsync<CreatedSubtasks>("create_subtasks", new { subtasks = new { parentId = _task, names = new[] { "A1", "A2" }, place = new { isAtStart = true } } })).Ids.ToArray();
        long[] after = (await agent.ReadAsync<CreatedSubtasks>("create_subtasks", new { subtasks = new { parentId = _task, names = new[] { "B1", "B2" }, place = new { afterSubtaskId = first[0] } } })).Ids.ToArray();
        await agent.ReadAsync<CreatedSubtasks>("create_subtasks", new { subtasks = new { parentId = _task, sectionId = section, names = new[] { "S1", "S2" } } });

        Assert.Equal(["A1", "A2", "B", "B1", "B2", "C"], await SubtaskNamesAsync(null));
        Assert.Equal(["S1", "S2"], await SubtaskNamesAsync(section));
        Assert.Equal(6, first.Length + atStart.Length + after.Length);

        await agent.CallOkAsync("move_subtask", new { move = new { subtaskId = first[1], place = new { isAtStart = true } } });
        await agent.CallOkAsync("move_subtask", new { move = new { subtaskId = atStart[0], place = new { afterSubtaskId = first[1] } } });
        await agent.CallOkAsync("move_subtask", new { move = new { subtaskId = after[0], sectionId = section } });

        Assert.Equal(["C", "A1", "A2", "B", "B2"], await SubtaskNamesAsync(null));
        Assert.Equal(["S1", "S2", "B1"], await SubtaskNamesAsync(section));
    }

    [Fact]
    public async Task An_agents_description_replaces_a_persons_which_stays_in_the_history_and_settles_its_Mentions_at_once()
    {
        await _mona.DescribeAsync(_task, "Mona's words.");
        await using McpClient agent = await OpenAsync(_mona);

        await agent.CallOkAsync("update_task", new { update = new { taskId = _task, description = $"Ask [Omar](hasana:person/{_omar.Id})." } });

        Assert.Equal(1, await _workspace.ToldAsync(_omar, NoticeKind.MentionedYou));
        IReadOnlyList<ActivityView> history = await _workspace.Server.Api<ITaskActivityService>(_mona.Browser).GetActivityAsync(_task, Ct);
        Assert.Equal(2, history.Count(entry => entry.Kind == ActivityKind.DescriptionChanged));
        Assert.Equal($"Ask [@Omar Haddad](hasana:person/{_omar.Id}).", (await agent.ReadAsync<AgentTask>("get_task", new { taskId = _task })).Description);
    }

    [Fact]
    public async Task An_assignee_outside_the_tasks_team_is_refused_and_one_inside_it_is_assigned()
    {
        await using McpClient agent = await OpenAsync(_mona);

        CallToolResult outside = await agent.CallToolAsync("update_task", Args(new { update = new { taskId = _task, assigneeId = _omar.Id } }), cancellationToken: Ct);
        await agent.CallOkAsync("update_task", new { update = new { taskId = _task, assigneeId = _huda.Id } });

        Assert.Equal("Refused: AssigneeNotInTeam.", McpClientCalls.CodesOf(outside));
        Assert.Equal(_huda.Id, (await _mona.Tasks.GetTaskAsync(_task, Ct)).Assignee!.Id);
    }

    [Fact]
    public async Task Listing_a_project_returns_what_its_List_shows_with_section_assignee_and_due_date()
    {
        long project = await _mona.CreateBacklogAsync("Daily", _art);
        long review = await _mona.Projects.AddSectionAsync(new NewSectionForm { ProjectId = project, Name = "Review" }, Ct);
        long loose = await _mona.QuickAddAsync(project, "Loose task");
        long inReview = await _mona.Tasks.QuickAddAsync(new QuickAddForm { ProjectId = project, SectionId = review, Name = "Reviewed task" }, Ct);
        long done = await _mona.QuickAddAsync(project, "Done task");
        await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = loose, Name = "A subtask" }, Ct);
        await _mona.AssignAsync(inReview, _huda.Id);
        await _mona.Dates.ChangeDatesAsync(new ChangeDatesForm { TaskId = inReview, Due = new DateUpdate(new DateOnly(2031, 5, 4)) }, Ct);
        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = done, Status = WorkStatus.Done }, Ct);
        ProjectDetail list = await _mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = project }, Ct);
        await using McpClient agent = await OpenAsync(_mona, AgentAccess.ReadOnly);

        AgentPage<AgentTaskRow> listed = await agent.ReadAsync<AgentPage<AgentTaskRow>>("list_tasks", new { list = new { projectId = project } });
        AgentPage<AgentTaskRow> inSection = await agent.ReadAsync<AgentPage<AgentTaskRow>>("list_tasks", new { list = new { projectId = project, sectionId = review } });

        Assert.Equal(list.Sections.SelectMany(section => section.Tasks).Select(task => task.Id), listed.Items.Select(row => row.Id));
        Assert.DoesNotContain(listed.Items, row => row.Name == "A subtask");
        Assert.Equal(WorkStatus.Done, listed.Items.Single(row => row.Id == done).Status);
        AgentTaskRow reviewed = listed.Items.Single(row => row.Id == inReview);
        Assert.Equal(("Review", "Huda Nasser", new DateOnly(2031, 5, 4), "Daily"), (reviewed.Section, reviewed.Assignee, reviewed.DueDate, reviewed.Project));
        Assert.Null(listed.Items.Single(row => row.Id == loose).Section);
        Assert.Equal(inReview, Assert.Single(inSection.Items).Id);
    }

    [Fact]
    public async Task Listing_a_project_pages_in_List_order_across_sections_and_a_page_boundary()
    {
        long project = await _mona.CreateProjectAsync("Long list", _art);
        long review = await _mona.Projects.AddSectionAsync(new NewSectionForm { ProjectId = project, Name = "Review" }, Ct);
        for (int index = 1; index <= 30; index++)
            await _mona.Tasks.QuickAddAsync(new QuickAddForm { ProjectId = project, SectionId = review, Name = $"Reviewed {index:00}" }, Ct);

        for (int index = 1; index <= 30; index++)
            await _mona.QuickAddAsync(project, $"Loose {index:00}");

        ProjectDetail list = await _mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = project }, Ct);
        await using McpClient agent = await OpenAsync(_mona, AgentAccess.ReadOnly);

        AgentPage<AgentTaskRow> first = await agent.ReadAsync<AgentPage<AgentTaskRow>>("list_tasks", new { list = new { projectId = project } });
        AgentPage<AgentTaskRow> second = await agent.ReadAsync<AgentPage<AgentTaskRow>>("list_tasks", new { list = new { projectId = project, cursor = first.NextCursor } });

        Assert.Equal((50, 10, null), (first.Items.Count, second.Items.Count, second.NextCursor));
        Assert.Equal(list.Sections.SelectMany(section => section.Tasks).Select(task => task.Id), first.Items.Concat(second.Items).Select(row => row.Id));
        Assert.Equal(("Loose 30", "Reviewed 01"), (first.Items[29].Name, first.Items[30].Name));
        Assert.Equal("Review", second.Items[0].Section);
    }

    [Fact]
    public async Task Listing_by_a_query_gives_each_row_its_section_assignee_and_due_date()
    {
        long project = await _mona.CreateProjectAsync("Query list", _art);
        long review = await _mona.Projects.AddSectionAsync(new NewSectionForm { ProjectId = project, Name = "Review" }, Ct);
        long found = await _mona.Tasks.QuickAddAsync(new QuickAddForm { ProjectId = project, SectionId = review, Name = "Needle task" }, Ct);
        await _mona.AssignAsync(found, _huda.Id);
        await _mona.Dates.ChangeDatesAsync(new ChangeDatesForm { TaskId = found, Due = new DateUpdate(new DateOnly(2031, 6, 1)) }, Ct);
        await using McpClient agent = await OpenAsync(_mona, AgentAccess.ReadOnly);

        AgentPage<AgentTaskRow> listed = await agent.ReadAsync<AgentPage<AgentTaskRow>>("list_tasks", new { list = new { query = "Needle" } });

        AgentTaskRow row = Assert.Single(listed.Items);
        Assert.Equal(("Query list", "Review", "Huda Nasser", new DateOnly(2031, 6, 1)), (row.Project, row.Section, row.Assignee, row.DueDate));
    }

    [Fact]
    public async Task Lists_return_fifty_at_a_time_with_a_cursor_for_the_next_page()
    {
        long project = await _mona.CreateProjectAsync("Many", _art);
        for (int index = 1; index <= 55; index++)
            await _mona.QuickAddAsync(project, $"Task {index:00}");

        await using McpClient agent = await OpenAsync(_mona, AgentAccess.ReadOnly);
        AgentPage<AgentTaskRow> first = await agent.ReadAsync<AgentPage<AgentTaskRow>>("list_tasks", new { list = new { projectId = project } });
        AgentPage<AgentTaskRow> second = await agent.ReadAsync<AgentPage<AgentTaskRow>>("list_tasks", new { list = new { projectId = project, cursor = first.NextCursor } });
        AgentPage<AgentTaskRow> found = await agent.ReadAsync<AgentPage<AgentTaskRow>>("list_tasks", new { list = new { query = "Task", projectId = project } });
        CallToolResult invalid = await agent.CallToolAsync("list_tasks", Args(new { list = new { projectId = project, cursor = "x" } }), cancellationToken: Ct);

        Assert.Equal((50, 5, null), (first.Items.Count, second.Items.Count, second.NextCursor));
        Assert.NotNull(first.NextCursor);
        Assert.Equal(55, first.Items.Concat(second.Items).Select(row => row.Id).Distinct().Count());
        Assert.Equal(50, found.Items.Count);
        Assert.Equal("Refused: InvalidAgentPage.", McpClientCalls.CodesOf(invalid));
    }

    [Fact]
    public async Task A_search_pages_through_every_match_past_a_hundred_and_list_my_tasks_pages_too()
    {
        long project = await _mona.CreateProjectAsync("Bulk", _art);
        for (int index = 1; index <= 120; index++)
            await _mona.AssignAsync(await _mona.QuickAddAsync(project, $"Bulk {index:000}"), _huda.Id);

        await using McpClient agent = await OpenAsync(_huda, AgentAccess.ReadOnly);
        List<long> reached = new();
        string? cursor = null;
        do
        {
            AgentSearchResults page = await agent.ReadAsync<AgentSearchResults>("search", new { search = new { query = "Bulk", kind = "Task", cursor } });
            reached.AddRange(page.Tasks.Items.Select(row => row.Id));
            cursor = page.Tasks.NextCursor;
            Assert.Equal(120, page.Tasks.Total);
        }
        while (cursor is not null);

        List<long> mine = new();
        cursor = null;
        do
        {
            AgentPage<AgentTaskRow> page = await agent.ReadAsync<AgentPage<AgentTaskRow>>("list_my_tasks", new { mine = new { cursor } });
            Assert.True(page.Items.Count <= 50);
            mine.AddRange(page.Items.Select(row => row.Id));
            cursor = page.NextCursor;
        }
        while (cursor is not null);

        Assert.Equal(120, reached.Distinct().Count());
        Assert.Equal(120, mine.Distinct().Count());
    }

    [Fact]
    public async Task Handing_a_task_to_another_team_is_refused_with_a_reason_and_the_rest_of_the_call_is_undone()
    {
        await using McpClient agent = await OpenAsync(_mona);

        CallToolResult refused = await agent.CallToolAsync("update_task", Args(new { update = new { taskId = _task, name = "Renamed", teamId = _air } }), cancellationToken: Ct);

        Assert.Equal("Refused: AgentHandOffNotAllowed.", McpClientCalls.CodesOf(refused));
        Assert.Equal("Sketch the hero", (await _mona.Tasks.GetTaskAsync(_task, Ct)).Name);
    }

    [Fact]
    public async Task A_create_whose_team_request_is_refused_leaves_no_task_behind()
    {
        await using McpClient agent = await OpenAsync(_mona);

        CallToolResult refused = await agent.CallToolAsync("create_task", Args(new { task = new { projectId = _project, name = "Bare task", requestToTeamId = 999_999 } }), cancellationToken: Ct);

        Assert.True(refused.IsError);
        AgentPage<AgentTaskRow> listed = await agent.ReadAsync<AgentPage<AgentTaskRow>>("list_tasks", new { list = new { projectId = _project } });
        Assert.DoesNotContain(listed.Items, row => row.Name == "Bare task");
    }

    [Fact]
    public async Task Search_and_list_tasks_take_typed_operators_and_list_my_tasks_the_persons_own()
    {
        await _mona.AssignAsync(_task, _huda.Id);
        await using McpClient agent = await OpenAsync(_huda, AgentAccess.ReadOnly);

        AgentPage<AgentTaskRow> mine = await agent.ReadAsync<AgentPage<AgentTaskRow>>("list_tasks", new { list = new { query = "assignee:me" } });
        AgentSearchResults found = await agent.ReadAsync<AgentSearchResults>("search", new { search = new { query = "hero" } });
        AgentPage<AgentTaskRow> queue = await agent.ReadAsync<AgentPage<AgentTaskRow>>("list_my_tasks", new { mine = new { } });
        CallToolResult none = await agent.CallToolAsync("list_tasks", Args(new { list = new { } }), cancellationToken: Ct);

        Assert.Equal(_task, Assert.Single(mine.Items).Id);
        Assert.Equal(_task, Assert.Single(found.Tasks.Items).Id);
        AgentTaskRow row = Assert.Single(queue.Items);
        Assert.Equal((_task, AgentMyTasksPart.YourMove), (row.Id, row.Part));
        Assert.Equal("Refused: AgentListNeedsProjectOrQuery.", McpClientCalls.CodesOf(none));
    }

    [Fact]
    public async Task An_agent_attaches_files_and_links_to_a_task_a_comment_and_a_waiting_review_round_under_the_apps_rules()
    {
        await _mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = _task, Deliverables = [new DeliverableForm { ReviewerIds = [_huda.Id] }] }, Ct);
        await using McpClient agent = await OpenAsync(_mona);
        string file = Convert.ToBase64String([1, 2, 3]);

        await agent.CallOkAsync("add_attachments", new { attachments = new { taskId = _task, files = new[] { new { name = "plan.md", contentBase64 = file } }, links = new[] { new { url = "https://example.com/plan" } } } });
        await agent.CallOkAsync("add_comment", new { comment = new { taskId = _task, body = "Evidence", files = new[] { new { name = "proof.png", contentBase64 = file } }, links = new[] { new { url = "https://example.com/proof", name = "Proof" } } } });
        AgentTask seen = await agent.ReadAsync<AgentTask>("get_task", new { taskId = _task });
        AgentDeliverable deliverable = Assert.Single(seen.Review);
        await agent.CallOkAsync("add_attachments", new { attachments = new { taskId = _task, deliverableId = deliverable.Id, round = deliverable.Round, links = new[] { new { url = "https://example.com/round" } } } });

        AgentTask after = await agent.ReadAsync<AgentTask>("get_task", new { taskId = _task });
        Assert.Contains(after.Attachments, attachment => attachment.Name == "plan.md");
        Assert.Contains(after.Attachments, attachment => attachment.Url == "https://example.com/plan");
        Assert.Contains(Assert.Single(after.Comments.Items).Attachments, attachment => attachment.Name == "proof.png");
        Assert.Contains(Assert.Single(after.Comments.Items).Attachments, attachment => attachment.Url == "https://example.com/proof");
        Assert.Equal("https://example.com/round", Assert.Single(Assert.Single(after.Review).Attachments).Url);

        CallToolResult script = await agent.CallToolAsync("add_attachments", Args(new { attachments = new { taskId = _task, links = new[] { new { url = "javascript:alert(1)" } } } }), cancellationToken: Ct);
        CallToolResult notBase64 = await agent.CallToolAsync("add_attachments", Args(new { attachments = new { taskId = _task, files = new[] { new { name = "x.png", contentBase64 = "***" } } } }), cancellationToken: Ct);
        Assert.Equal("Refused: InvalidLink.", McpClientCalls.CodesOf(script));
        Assert.Equal("Refused: InvalidAgentFile.", McpClientCalls.CodesOf(notBase64));
    }

    [Fact]
    public async Task A_mention_an_agent_writes_makes_the_person_follow_and_tells_them_as_in_the_app()
    {
        await using McpClient agent = await OpenAsync(_mona);

        await agent.CallOkAsync("add_comment", new { comment = new { taskId = _task, body = $"Over to [Huda](hasana:person/{_huda.Id})." } });

        Assert.Contains((await _mona.Tasks.GetTaskAsync(_task, Ct)).Followers, follower => follower.Id == _huda.Id);
        IReadOnlyList<InboxItemView> told = await _workspace.Server.Api<IInboxService>(_huda.Browser).GetItemsAsync(InboxQueue.Activity, Ct);
        Assert.Contains(told, item => item is { Kind: NoticeKind.MentionedYou } && item.TaskId == _task);
    }

    [Fact]
    public async Task A_task_is_created_as_a_request_to_a_teams_intake_with_its_files_and_links()
    {
        await using McpClient agent = await OpenAsync(_mona);
        string file = Convert.ToBase64String([1, 2, 3]);

        CreatedItem created = await agent.ReadAsync<CreatedItem>("create_task", new { task = new { projectId = _project, name = "Build the rig", requestToTeamId = _air, files = new[] { new { name = "rig.md", contentBase64 = file } }, links = new[] { new { url = "https://example.com/rig" } } } });

        TaskDetail detail = await _mona.Tasks.GetTaskAsync(created.Id, Ct);
        Assert.Equal(("Air", null), (detail.AssigneeTeam?.Name, detail.Assignee?.Name));
        Assert.Equal(_mona.Id, detail.Requester!.Id);
        Assert.Equal(2, detail.Attachments!.Count);
    }

    [Fact]
    public async Task A_request_to_another_team_carries_the_Due_date_and_Repeat_set_on_create_task()
    {
        long engineering = await _workspace.CreateTeamAsync("Engineering");
        await using McpClient agent = await OpenAsync(_mona);

        CreatedItem created = await agent.ReadAsync<CreatedItem>("create_task", new { task = new { projectId = _project, name = "Service the lifts", requestToTeamId = engineering, dueDate = "2027-01-15", repeat = new { kind = "WorkingDays" } } });

        TaskDetail detail = await _mona.Tasks.GetTaskAsync(created.Id, Ct);
        Assert.Equal(("Engineering", new DateOnly(2027, 1, 15), RepeatKind.WorkingDays), (detail.AssigneeTeam?.Name, detail.DueDate, detail.Repeat?.Pattern.Kind));
    }

    [Fact]
    public async Task A_lead_of_the_receiving_team_sends_a_Due_date_and_Repeat_with_their_request_on_create_task()
    {
        long engineering = await _workspace.CreateTeamAsync("Engineering");
        TestWorkspace.Member sami = await _workspace.AddPersonToAsync("Sami Nasser", (_art, TeamRole.Member));
        await using (HasanaDbContext db = _workspace.OpenDatabase())
        {
            db.TeamMemberships.Add(new TeamMembership { TeamId = engineering, PersonId = sami.Id, Role = TeamRole.Lead });
            await db.SaveChangesAsync(Ct);
        }

        await using McpClient agent = await OpenAsync(sami);

        CreatedItem created = await agent.ReadAsync<CreatedItem>("create_task", new { task = new { projectId = _project, name = "Service the lifts", requestToTeamId = engineering, dueDate = "2027-01-15", repeat = new { kind = "WorkingDays" } } });

        TaskDetail detail = await sami.Tasks.GetTaskAsync(created.Id, Ct);
        Assert.Equal(("Engineering", new DateOnly(2027, 1, 15), RepeatKind.WorkingDays), (detail.AssigneeTeam?.Name, detail.DueDate, detail.Repeat?.Pattern.Kind));
    }

    [Fact]
    public async Task Tags_and_custom_field_values_follow_the_projects_lists()
    {
        await _mona.Tags.CreateTagAsync(new NewProjectTagForm { ProjectId = _project, Name = "Urgent" }, Ct);
        long note = await _mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = _project, Name = "Note" }, Ct);
        long size = await _mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = _project, Name = "Size", Kind = CustomFieldKind.Dropdown, OptionNames = ["Small", "Large"] }, Ct);
        await using McpClient agent = await OpenAsync(_mona);

        await agent.CallOkAsync("update_task", new { update = new { taskId = _task, addTags = new[] { "urgent", "Fresh" }, fields = new object[] { new { fieldId = note, text = "Hello" }, new { fieldId = size, option = "large" } } } });

        AgentTask read = await agent.ReadAsync<AgentTask>("get_task", new { taskId = _task });
        Assert.Equal(["Fresh", "Urgent"], read.Tags.Select(tag => tag.Name).Order().ToArray());
        Assert.Equal(("Hello", "Large"), (read.Fields.Single(field => field.FieldId == note).Value, read.Fields.Single(field => field.FieldId == size).Value));

        await agent.CallOkAsync("update_task", new { update = new { taskId = _task, removeTags = new[] { "URGENT" } } });
        CallToolResult unknown = await agent.CallToolAsync("update_task", McpClientCalls.Args(new { update = new { taskId = _task, fields = new object[] { new { fieldId = 999_999, text = "x" } } } }), cancellationToken: Ct);

        Assert.Equal(["Fresh"], (await agent.ReadAsync<AgentTask>("get_task", new { taskId = _task })).Tags.Select(tag => tag.Name).ToArray());
        Assert.Equal("Refused: FieldNotOnTask.", McpClientCalls.CodesOf(unknown));
    }

    [Fact]
    public async Task A_private_project_or_file_in_a_description_reads_as_private_to_an_agent_that_may_not_read_it()
    {
        long secretProject = (await _mona.Projects.GetProjectsAsync(Ct)).Single(project => project.Name == "Zeppelin programme").Id;
        long secretFile = await new AttachmentCalls(_workspace, _mona).UploadAsync(new AttachmentPlace { TaskId = _secretTask }, "zeppelin.png");
        await _mona.DescribeAsync(_task, $"[Zeppelin programme](hasana:project/{secretProject}) ![zeppelin.png](hasana:attachment/{secretFile})");
        await _mona.AssignAsync(_task, _huda.Id);
        await using McpClient agent = await OpenAsync(_huda, AgentAccess.ReadOnly);

        AgentTask read = await agent.ReadAsync<AgentTask>("get_task", new { taskId = _task });

        Assert.Equal($"[Private project](hasana:project/{secretProject}) ![Private attachment](hasana:attachment/{secretFile})", read.Description);
        Assert.DoesNotContain("eppelin", read.Description);
    }

    [Fact]
    public async Task An_agent_reads_and_writes_a_pictures_size_and_its_checklists_are_saved_as_plain_lists()
    {
        long picture = await new AttachmentCalls(_workspace, _mona).UploadAsync(new AttachmentPlace { TaskId = _task }, "hero.png");
        await _mona.DescribeAsync(_task, $"![](hasana:attachment/{picture}?size=small)");
        await using McpClient agent = await OpenAsync(_mona);

        string before = (await agent.ReadAsync<AgentTask>("get_task", new { taskId = _task })).Description;
        await agent.CallOkAsync("update_task", new { update = new { taskId = _task, description = $"- [x] Rig\n\n{before.Replace("small", "full")}" } });
        await agent.CallOkAsync("add_comment", new { comment = new { taskId = _task, body = "- [ ] Print" } });
        await agent.CallOkAsync("post_status_update", new { statusUpdate = new { projectId = _project, value = "OnTrack", title = "Week one", currentProgress = "- [x] Hero", nextSteps = "1. [ ] Post" } });

        Assert.Equal($"![hero.png](hasana:attachment/{picture}?size=small)", before);
        AgentTask after = await agent.ReadAsync<AgentTask>("get_task", new { taskId = _task });
        Assert.Equal($"- Rig\n\n![hero.png](hasana:attachment/{picture}?size=full)", after.Description);
        Assert.Equal("- Print", Assert.Single(after.Comments.Items).Body);
        AgentStatusUpdate update = (await agent.ReadAsync<AgentProject>("get_project", new { projectId = _project })).LatestStatusUpdate!;
        Assert.Equal(("- Hero", "1. Post"), (update.CurrentProgress, update.NextSteps));
    }

    [Fact]
    public async Task An_agent_posts_edits_reads_and_deletes_Status_updates_as_its_person_could()
    {
        await using McpClient agent = await OpenAsync(_mona);

        await agent.CallOkAsync("post_status_update", new { statusUpdate = new { projectId = _project, value = "OnTrack", title = "Week one", currentProgress = $"For [Omar](hasana:person/{_omar.Id}).", nextSteps = "Print." } });
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await agent.CallOkAsync("post_status_update", new { statusUpdate = new { projectId = _project, value = "AtRisk", title = "Week two" } });
        AgentProject posted = await agent.ReadAsync<AgentProject>("get_project", new { projectId = _project });
        long first = Assert.Single(posted.EarlierStatusUpdates).Id;
        await agent.CallOkAsync("edit_status_update", new { statusUpdate = new { statusUpdateId = first, title = "Week one, revised" } });
        AgentProject edited = await agent.ReadAsync<AgentProject>("get_project", new { projectId = _project, statusUpdateId = first });
        await agent.CallOkAsync("delete_status_update", new { statusUpdateId = posted.LatestStatusUpdate!.Summary.Id });
        AgentProject left = await agent.ReadAsync<AgentProject>("get_project", new { projectId = _project });

        Assert.Equal(("Week two", StatusUpdateValue.AtRisk, "Mona Al-Saud[bot]"), (posted.LatestStatusUpdate.Summary.Title, posted.LatestStatusUpdate.Summary.Value, posted.LatestStatusUpdate.Summary.Author!.Name));
        Assert.NotNull(posted.LatestStatusUpdate.Progress);
        AgentStatusUpdate requested = edited.RequestedStatusUpdate!;
        Assert.Equal(("Week one, revised", StatusUpdateValue.OnTrack, true, "Print."), (requested.Summary.Title, requested.Summary.Value, requested.Summary.IsEdited, requested.NextSteps));
        Assert.Contains($"[@Omar Haddad](hasana:person/{_omar.Id})", requested.CurrentProgress);
        Assert.Equal((first, 0), (left.LatestStatusUpdate!.Summary.Id, left.EarlierStatusUpdates.Count));
    }

    [Fact]
    public async Task An_agent_comments_on_a_Status_update_in_words_only_naming_exactly_one_place()
    {
        long update = await _workspace.Server.Api<IStatusUpdateService>(_mona.Browser).PostAsync(new NewStatusUpdateForm { ProjectId = _project, Value = StatusUpdateValue.OnTrack, Title = "Week one" }, Ct);
        await using McpClient agent = await OpenAsync(_huda);

        long commentId = (await agent.ReadAsync<CreatedItem>("add_comment", new { comment = new { statusUpdateId = update, body = "Looks good." } })).Id;
        CallToolResult withLink = await agent.CallToolAsync("add_comment", Args(new { comment = new { statusUpdateId = update, body = "See", links = new[] { new { url = "https://example.com" } } } }), cancellationToken: Ct);
        CallToolResult both = await agent.CallToolAsync("add_comment", Args(new { comment = new { statusUpdateId = update, taskId = _task, body = "Both" } }), cancellationToken: Ct);
        CallToolResult neither = await agent.CallToolAsync("add_comment", Args(new { comment = new { body = "Nowhere" } }), cancellationToken: Ct);
        CallToolResult withFile = await agent.CallToolAsync("add_comment",
            Args(new { comment = new { statusUpdateId = update, body = "See", files = new[] { new { name = "a.txt", contentBase64 = Convert.ToBase64String("a"u8.ToArray()) } } } }), cancellationToken: Ct);
        JsonElement place = (await agent.ListToolsAsync(cancellationToken: Ct)).Single(tool => tool.Name == "add_comment").JsonSchema.GetProperty("properties").GetProperty("comment");

        CommentView added = Assert.Single((await _workspace.Server.Api<IStatusUpdateCommentService>(_mona.Browser).GetCommentsAsync([update], Ct))[update]);
        Assert.Equal((commentId, "Huda Nasser[bot]"), (added.Id, added.Author.Name));
        Assert.Equal(Enumerable.Repeat("Refused: InvalidCommentPlace.", 4), new[] { withLink, withFile, both, neither }.Select(McpClientCalls.CodesOf));
        Assert.False(place.TryGetProperty("required", out JsonElement required) && required.EnumerateArray().Any(name => name.GetString() is "taskId" or "statusUpdateId"));
        Assert.All(new[] { "taskId", "statusUpdateId" }, name => Assert.Contains("Exactly one of taskId and statusUpdateId is required.", place.GetProperty("properties").GetProperty(name).GetProperty("description").GetString()));
        Assert.Contains(await _workspace.Server.Api<IInboxService>(_mona.Browser).GetItemsAsync(InboxQueue.Activity, Ct), item => item.Kind == NoticeKind.CommentedOnStatusUpdate);
    }

    [Fact]
    public async Task An_agent_completes_a_project_only_after_a_Complete_update_and_reopens_it()
    {
        await using McpClient agent = await OpenAsync(_mona);

        CallToolResult refused = await agent.CallToolAsync("set_project_completed", Args(new { projectId = _project, isCompleted = true }), cancellationToken: Ct);
        Assert.True(refused.IsError);
        Assert.Equal("Refused: ProjectCompletionNeedsCompleteUpdate.", McpClientCalls.CodesOf(refused));

        await agent.CallOkAsync("post_status_update", new { statusUpdate = new { projectId = _project, value = "Complete", title = "Shipped" } });
        Assert.True((await agent.ReadAsync<AgentProject>("get_project", new { projectId = _project })).IsCompleted);
        await agent.CallOkAsync("set_project_completed", new { projectId = _project, isCompleted = false });
        Assert.False((await agent.ReadAsync<AgentProject>("get_project", new { projectId = _project })).IsCompleted);
        await agent.CallOkAsync("set_project_completed", new { projectId = _project, isCompleted = true });

        Assert.True((await agent.ReadAsync<AgentProject>("get_project", new { projectId = _project })).IsCompleted);
        IReadOnlyList<ProjectActivityView> activity = await _workspace.Server.Api<IProjectOverviewService>(_mona.Browser).GetActivityAsync(_project, Ct);
        Assert.Equal([(ProjectActivityKind.Completed, true), (ProjectActivityKind.Reopened, true), (ProjectActivityKind.Completed, true)],
            activity.Where(entry => entry.Kind is ProjectActivityKind.Completed or ProjectActivityKind.Reopened).Select(entry => (entry.Kind, entry.Actor.Name == "Mona Al-Saud[bot]")));
    }

    [Fact]
    public async Task An_agent_reads_whether_a_project_is_archived_and_its_Shift_mode()
    {
        await using McpClient agent = await OpenAsync(_mona);
        AgentProject open = await agent.ReadAsync<AgentProject>("get_project", new { projectId = _project });
        await _mona.Projects.SetArchivedAsync(new ProjectArchiveForm { ProjectId = _project, IsArchived = true }, Ct);
        await _mona.Projects.SetShiftModeAsync(new ShiftModeForm { ProjectId = _project, ShiftMode = ShiftMode.MaintainBuffer }, Ct);

        AgentProject archived = await agent.ReadAsync<AgentProject>("get_project", new { projectId = _project });

        Assert.Equal((false, ShiftMode.ConsumeBuffer), (open.IsArchived, open.ShiftMode));
        Assert.Equal((true, ShiftMode.MaintainBuffer), (archived.IsArchived, archived.ShiftMode));
    }

    [Fact]
    public async Task An_agent_is_told_a_Backlog_never_completes()
    {
        long backlog = await _mona.CreateBacklogAsync("Daily", _art);
        await using McpClient agent = await OpenAsync(_mona);

        CallToolResult refused = await agent.CallToolAsync("set_project_completed", Args(new { projectId = backlog, isCompleted = true }), cancellationToken: Ct);

        Assert.True(refused.IsError);
        Assert.Equal("Refused: StatusUpdateNeedsDeliveryProject.", McpClientCalls.CodesOf(refused));
    }

    [Fact]
    public async Task An_agent_reads_a_Backlog_s_health()
    {
        long backlog = await _mona.CreateBacklogAsync("Daily", _art);
        long task = await _mona.QuickAddAsync(backlog, "Sweep");
        await using McpClient agent = await OpenAsync(_mona, AgentAccess.ReadOnly);

        AgentProject read = await agent.ReadAsync<AgentProject>("get_project", new { projectId = backlog });

        Assert.Equal(new BacklogHealth(1, new OldestOpenTask(0, task, "Sweep"), 0, 14), read.BacklogHealth);
        Assert.Null((await agent.ReadAsync<AgentProject>("get_project", new { projectId = _project })).BacklogHealth);
    }

    private async Task Mention(TestWorkspace.Member person) =>
        await _mona.DescribeAsync(_task, $"[{person.Id}](hasana:person/{person.Id})");

    private async Task<string[]> SubtaskNamesAsync(long? section) =>
        (await _mona.Tasks.GetTaskAsync(_task, Ct)).SubtaskSections.Single(candidate => candidate.Id == section).Tasks.Select(row => row.Name).ToArray();

    private ICommentService Comments(TestWorkspace.Member member) => _workspace.Server.Api<ICommentService>(member.Browser);

    private async Task<McpClient> OpenAsync(TestWorkspace.Member person, AgentAccess access = AgentAccess.ReadAndChange) =>
        await _workspace.Server.Agents.OpenMcpAsync((await _workspace.Server.Agents.ConnectAsync(person.Browser, access)).AccessToken);

    private static Dictionary<string, object?> Args(object arguments) => McpClientCalls.Args(arguments);

    private static Dictionary<string, object?> Named(string tool, object arguments) => new() { ["tool"] = tool, ["args"] = Args(arguments) };
}
