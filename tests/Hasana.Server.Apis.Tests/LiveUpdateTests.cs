using System.Net;
using System.Text.Json;
using Hasana.Application.Comments;
using Hasana.Application.Decisions;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Sections;
using Hasana.Domain.Reviews;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Projects;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Server.Client.LiveUpdates;
using Microsoft.AspNetCore.Components;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

public sealed class LiveUpdateTests(PostgresContainer postgres) : IAsyncLifetime
{
    /// <summary>How long a test whose change would hang on a publisher that never answers runs before it fails.</summary>
    private const int HANG_LIMIT_MILLISECONDS = 60_000;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _omar = null!;
    private long _art;
    private long _project;

    public async ValueTask InitializeAsync()
    {
        ArtCast cast = await ArtCast.StartAsync(await TestWorkspace.StartAsync(postgres));
        (_workspace, _art, _mona) = (cast.Workspace, cast.ArtId, cast.Mona);
        _omar = await _workspace.AddPersonToAsync("Omar Haddad", (_art, TeamRole.Member));
        _project = await _mona.CreateProjectAsync("Spring release", _art);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_task_added_by_one_member_reaches_another_watching_the_project()
    {
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(new LiveItem(LiveItemKind.Project, _project), signal.SignalAsync);

        await _mona.QuickAddAsync(_project, "Sketch the hero");

        await signal.WaitAsync();
    }

    [Fact]
    public async Task A_start_date_change_alone_reaches_a_member_watching_the_task_and_its_project()
    {
        long sketch = await _mona.QuickAddAsync(_project, "Sketch the hero");
        await _mona.AssignAsync(sketch, _mona.Id);
        await _mona.Dates.ChangeDatesAsync(new ChangeDatesForm { TaskId = sketch, Due = new DateUpdate(new DateOnly(2026, 12, 28)) }, Ct);
        ChangeSignal onTask = new();
        ChangeSignal onProject = new();
        IChangeFeed feed = _workspace.Server.ChangeFeed(_omar.Browser);
        await using IAsyncDisposable taskWatch = await feed.WatchAsync(new LiveItem(LiveItemKind.Task, sketch), onTask.SignalAsync);
        await using IAsyncDisposable projectWatch = await feed.WatchAsync(new LiveItem(LiveItemKind.Project, _project), onProject.SignalAsync);

        await _mona.Dates.ChangeDatesAsync(ChangeDatesForm.ForStartDate(sketch, new DateOnly(2026, 12, 21)), Ct);

        await onTask.WaitAsync();
        await onProject.WaitAsync();
    }

    [Fact]
    public async Task Deleting_and_restoring_a_comment_on_a_Status_update_reaches_the_Inbox_that_holds_it()
    {
        IStatusUpdateCommentService comments = _workspace.Server.Api<IStatusUpdateCommentService>(_mona.Browser);
        long update = await _workspace.Server.Api<IStatusUpdateService>(_mona.Browser).PostAsync(new NewStatusUpdateForm { ProjectId = _project, Value = StatusUpdateValue.OnTrack, Title = "Week one" }, Ct);
        long comment = await comments.AddCommentAsync(new NewStatusUpdateCommentForm { StatusUpdateId = update, Body = $"See this [@x](hasana:person/{_omar.Id})" }, Ct);
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(new LiveItem(LiveItemKind.Inbox, _omar.Id), signal.SignalAsync);

        await comments.DeleteCommentAsync(comment, Ct);
        await signal.WaitAsync();
        await comments.RestoreCommentAsync(comment, Ct);
        await signal.WaitAsync();
    }

    [Fact]
    public async Task A_status_change_reaches_a_member_watching_the_task_and_nobody_watching_another_task()
    {
        long sketch = await _mona.QuickAddAsync(_project, "Sketch the hero");
        long ink = await _mona.QuickAddAsync(_project, "Ink the hero");
        ChangeSignal onSketch = new();
        ChangeSignal onInk = new();
        IChangeFeed feed = _workspace.Server.ChangeFeed(_omar.Browser);
        await using IAsyncDisposable sketchWatch = await feed.WatchAsync(new LiveItem(LiveItemKind.Task, sketch), onSketch.SignalAsync);
        await using IAsyncDisposable inkWatch = await feed.WatchAsync(new LiveItem(LiveItemKind.Task, ink), onInk.SignalAsync);

        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = sketch, Status = WorkStatus.InProgress }, Ct);

        await onSketch.WaitAsync();
        await onInk.AssertNoneAsync();
    }

    [Fact]
    public async Task A_comment_reaches_a_member_watching_the_task()
    {
        long task = await _mona.QuickAddAsync(_project, "Sketch the hero");
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(new LiveItem(LiveItemKind.Task, task), signal.SignalAsync);

        await _workspace.Server.Api<ICommentService>(_mona.Browser).AddCommentAsync(new NewCommentForm { TaskId = task, Body = "Looks good" }, Ct);

        await signal.WaitAsync();
    }

    [Fact]
    public async Task A_verdict_that_only_comments_reaches_a_member_watching_the_task()
    {
        long task = await _mona.QuickAddAsync(_project, "Sketch the hero");
        await _mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = task, Deliverables = [new DeliverableForm { ReviewerIds = [_omar.Id] }] }, Ct);
        long deliverable = (await _mona.Tasks.GetTaskAsync(task, Ct)).Review!.Deliverables[0].Id;
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_mona.Browser).WatchAsync(new LiveItem(LiveItemKind.Task, task), signal.SignalAsync);

        await _omar.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = task, DeliverableId = deliverable, Round = 1, Verdict = Verdict.Comment, Comment = "Looking" }, Ct);

        await signal.WaitAsync();
    }

    [Fact]
    public async Task A_subtask_added_to_a_task_reaches_a_member_watching_the_task()
    {
        long parent = await _mona.QuickAddAsync(_project, "Sketch the hero");
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(new LiveItem(LiveItemKind.Task, parent), signal.SignalAsync);

        await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = parent, Name = "Pose" }, Ct);

        await signal.WaitAsync();
    }

    [Fact]
    public async Task A_change_to_sections_reaches_a_member_watching_the_task_or_the_project()
    {
        long task = await _mona.QuickAddAsync(_project, "Sketch the hero");
        long projectSection = await _mona.Projects.AddSectionAsync(new NewSectionForm { ProjectId = _project, Name = "Ink" }, Ct);
        ChangeSignal onTask = new();
        ChangeSignal onProject = new();
        IChangeFeed feed = _workspace.Server.ChangeFeed(_omar.Browser);
        await using IAsyncDisposable taskWatch = await feed.WatchAsync(new LiveItem(LiveItemKind.Task, task), onTask.SignalAsync);
        await using IAsyncDisposable projectWatch = await feed.WatchAsync(new LiveItem(LiveItemKind.Project, _project), onProject.SignalAsync);

        await _mona.SubtaskSections.AddSectionAsync(new NewSubtaskSectionForm { TaskId = task, Name = "Thumbnails" }, Ct);
        await onTask.WaitAsync();

        await _mona.Projects.RenameSectionAsync(new RenameSectionForm { OwnerId = _project, SectionId = projectSection, Name = "Inking" }, Ct);
        await onProject.WaitAsync();
    }

    [Fact]
    public async Task A_task_added_to_a_second_project_reaches_a_member_watching_that_project_and_one_moved_on_the_board_reaches_both()
    {
        long other = await _mona.CreateProjectAsync("Ideas", _art);
        long task = await _mona.QuickAddAsync(_project, "Sketch the hero");
        await _mona.QuickAddAsync(_project, "Ink the hero");
        ChangeSignal onOther = new();
        ChangeSignal onFirst = new();
        IChangeFeed feed = _workspace.Server.ChangeFeed(_omar.Browser);
        await using IAsyncDisposable otherWatch = await feed.WatchAsync(new LiveItem(LiveItemKind.Project, other), onOther.SignalAsync);

        await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = task, ProjectId = other }, Ct);

        await onOther.WaitAsync();
        long last = await _mona.QuickAddAsync(_project, "Outline");
        await using IAsyncDisposable firstWatch = await feed.WatchAsync(new LiveItem(LiveItemKind.Project, _project), onFirst.SignalAsync);
        await _mona.Homes.MoveTaskAsync(new MoveTaskForm { TaskId = task, ProjectId = _project, NeighbourId = last, IsAfterNeighbour = true }, Ct);
        await onFirst.WaitAsync();
    }

    [Fact]
    public async Task A_tag_a_field_value_and_a_follower_reach_a_member_watching_the_task()
    {
        long task = await _mona.QuickAddAsync(_project, "Sketch the hero");
        long notes = await _mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = _project, Name = "Notes" }, Ct);
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(new LiveItem(LiveItemKind.Task, task), signal.SignalAsync);

        await _mona.Tags.AddNewTagAsync(new NewTaskTagForm { TaskId = task, Name = "Urgent" }, Ct);
        await signal.WaitAsync();
        await _mona.Fields.SetFieldValueAsync(new SetFieldValueForm { TaskId = task, FieldId = notes, Text = "Mind the hands" }, Ct);
        await signal.WaitAsync();
        await _omar.Followers.FollowTaskAsync(task, Ct);
        await signal.WaitAsync();
    }

    [Fact]
    public async Task A_change_to_a_project_s_field_list_reaches_a_member_watching_its_fields()
    {
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(new LiveItem(LiveItemKind.ProjectFields, _project), signal.SignalAsync);

        long size = await _mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = _project, Name = "Size", Kind = CustomFieldKind.Dropdown, OptionNames = ["Small"] }, Ct);
        await signal.WaitAsync();
        CustomFieldOptionSummary small = (await _mona.Fields.GetProjectFieldsAsync(_project, Ct))[0].Options[0];
        await _mona.Fields.EditCustomFieldAsync(new EditCustomFieldForm { FieldId = size, Name = "Size", Options = [new(small.Id, "Tiny")] }, Ct);
        await signal.WaitAsync();
        await _mona.Fields.SetFieldListingAsync(new FieldListingForm { FieldId = size }, Ct);
        await signal.WaitAsync();
    }

    [Fact]
    public async Task A_change_to_a_project_s_tags_reaches_a_member_watching_them_and_the_other_projects_of_a_tag()
    {
        long other = await _mona.CreateProjectAsync("Autumn release", (await _mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _project }, Ct)).TeamId);
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(new LiveItem(LiveItemKind.ProjectTags, _project), signal.SignalAsync);

        await _mona.Tags.CreateTagAsync(new NewProjectTagForm { ProjectId = _project, Name = "Urgent" }, Ct);
        await signal.WaitAsync();
        long tag = (await _mona.Tags.GetProjectTagsAsync(_project, Ct))[0].Id;
        await _mona.Tags.CreateTagAsync(new NewProjectTagForm { ProjectId = other, Name = "Urgent" }, Ct);
        await signal.WaitAsync();
        await _mona.Tags.EditTagAsync(new EditTagForm { TagId = tag, Name = "Now", Colour = TagColour.Red }, Ct);
        await signal.WaitAsync();
        await _mona.Tags.RemoveProjectTagAsync(new ProjectTagForm { ProjectId = other, TagId = tag }, Ct);
        await signal.WaitAsync();
        await _mona.Tags.RemoveProjectTagAsync(new ProjectTagForm { ProjectId = _project, TagId = tag }, Ct);
        await signal.WaitAsync();
    }

    [Fact]
    public async Task A_section_added_to_a_project_reaches_a_member_watching_the_project()
    {
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(new LiveItem(LiveItemKind.Project, _project), signal.SignalAsync);

        await _mona.Projects.AddSectionAsync(new NewSectionForm { ProjectId = _project, Name = "Design" }, Ct);

        await signal.WaitAsync();
    }

    [Fact]
    public async Task A_task_landing_in_an_Intake_and_leaving_it_reaches_a_member_watching_that_Intake()
    {
        long engineering = await _workspace.CreateTeamAsync("Engineering");
        long design = await _workspace.CreateTeamAsync("Design");
        TestWorkspace.Member lina = await _workspace.AddPersonToAsync("Lina Haddad", (engineering, TeamRole.Lead));
        long task = await _mona.QuickAddAsync(_project, "Sketch the hero");
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(new LiveItem(LiveItemKind.Intake, engineering), signal.SignalAsync);

        await _mona.AssignTeamAsync(task, engineering);
        await signal.WaitAsync();
        await lina.AssignTeamAsync(task, design);

        await signal.WaitAsync();
    }

    [Fact]
    public async Task A_member_who_stopped_watching_hears_nothing_more()
    {
        long sketch = await _mona.QuickAddAsync(_project, "Sketch the hero");
        ChangeSignal signal = new();
        IChangeFeed feed = _workspace.Server.ChangeFeed(_omar.Browser);
        IAsyncDisposable watch = await feed.WatchAsync(new LiveItem(LiveItemKind.Project, _project), signal.SignalAsync);
        await using IAsyncDisposable other = await feed.WatchAsync(new LiveItem(LiveItemKind.Task, sketch), new ChangeSignal().SignalAsync);

        await watch.DisposeAsync();
        await _mona.QuickAddAsync(_project, "Ink the hero");

        await signal.AssertNoneAsync();
    }

    [Fact]
    public async Task A_project_created_by_one_member_reaches_another_watching_the_project_list()
    {
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(LiveItem.ProjectList, signal.SignalAsync);

        await _mona.CreateProjectAsync("Summer release", _art);

        await signal.WaitAsync();
    }

    [Fact]
    public async Task A_member_cannot_watch_a_project_or_task_that_cannot_be_read()
    {
        await using HubConnection connection = _workspace.Server.Connect(_omar.Browser);
        await connection.StartAsync(Ct);

        await Assert.ThrowsAsync<HubException>(() => connection.InvokeAsync(LiveUpdateMessages.WATCH, new LiveItem(LiveItemKind.Project, TestWorkspace.UNKNOWN_ID), Ct));
        await Assert.ThrowsAsync<HubException>(() => connection.InvokeAsync(LiveUpdateMessages.WATCH, new LiveItem(LiveItemKind.Task, TestWorkspace.UNKNOWN_ID), Ct));
        await Assert.ThrowsAsync<HubException>(() => connection.InvokeAsync(LiveUpdateMessages.WATCH, new LiveItem(LiveItemKind.ProjectTags, TestWorkspace.UNKNOWN_ID), Ct));
    }

    [Fact]
    public async Task A_saved_change_stays_saved_when_publishing_it_fails()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAsync(postgres, HasanaServer.FailingPublisher);
        long art = await workspace.CreateTeamAsync("Art");
        TestWorkspace.Member mona = await workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        long project = await mona.CreateProjectAsync("Spring release", art);

        long task = await mona.QuickAddAsync(project, "Sketch the hero");

        Assert.Equal("Sketch the hero", (await mona.Tasks.GetTaskAsync(task, Ct)).Name);
    }

    [Fact(Timeout = HANG_LIMIT_MILLISECONDS)]
    public async Task A_change_is_saved_without_waiting_for_a_publisher_that_never_answers()
    {
        HeldChangePublisher publisher = new();
        await using TestWorkspace workspace = await TestWorkspace.StartAsync(postgres, HasanaServer.HeldPublisher(publisher));
        try
        {
            long art = await workspace.CreateTeamAsync("Art");
            TestWorkspace.Member mona = await workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
            long project = await mona.CreateProjectAsync("Spring release", art);

            long task = await mona.QuickAddAsync(project, "Sketch the hero");

            await publisher.WaitForStartAsync(TestContext.Current.CancellationToken);
            Assert.Equal("Sketch the hero", (await mona.Tasks.GetTaskAsync(task, Ct)).Name);
        }
        finally
        {
            publisher.Release();
        }
    }

    [Fact]
    public async Task A_worker_with_a_Redis_address_publishes_to_members_on_a_web_container()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAsync(postgres, HasanaServer.Redis(postgres.RedisAddress));
        await using HasanaServer worker = new(postgres.SharedDatabase, HasanaServer.WorkerOnRedis(postgres.RedisAddress));
        long art = await workspace.CreateTeamAsync("Art");
        TestWorkspace.Member omar = await workspace.AddPersonToAsync("Omar Haddad", (art, TeamRole.Member));
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await workspace.Server.ChangeFeed(omar.Browser).WatchAsync(LiveItem.ProjectList, signal.SignalAsync);

        await worker.Services.GetRequiredService<IChangePublisher>().PublishAsync([LiveItem.ProjectList], Ct);

        await signal.WaitAsync();
    }

    [Fact]
    public async Task A_browser_that_is_not_signed_in_cannot_connect()
    {
        await using HubConnection connection = _workspace.Server.Connect(new CookieContainer());

        await Assert.ThrowsAnyAsync<HttpRequestException>(() => connection.StartAsync(Ct));
    }

    [Fact]
    public async Task With_a_Redis_address_a_change_on_one_web_container_reaches_a_member_on_another()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAsync(postgres, HasanaServer.Redis(postgres.RedisAddress));
        HasanaServer second = workspace.AddServer(HasanaServer.Redis(postgres.RedisAddress));

        await (await ChangeWatchedOnAsync(workspace, second)).WaitAsync();
    }

    [Fact]
    public async Task With_a_Redis_address_a_page_that_joined_by_list_hears_of_a_change_on_another_container_before_and_after_its_join()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAsync(postgres, HasanaServer.Redis(postgres.RedisAddress));
        HasanaServer second = workspace.AddServer(HasanaServer.Redis(postgres.RedisAddress));
        ArtCast cast = await ArtCast.StartAsync(workspace);
        long project = await cast.Mona.CreateProjectAsync("Spring release", cast.ArtId);
        List<LiveItem> shown = new();
        for (int number = 0; number < 3; number++)
            shown.Add(new LiveItem(LiveItemKind.Task, await cast.Mona.QuickAddAsync(project, $"Frame {number}")));

        BreakableNetwork network = new();
        IChangeFeed feed = second.ChangeFeedThrough(cast.Mona.Browser, network);
        await using IAsyncDisposable open = await feed.WatchAsync(new LiveItem(LiveItemKind.Drafts, cast.Mona.Id), () => Task.CompletedTask);
        ChangeSignal signal = new();
        long readAt = second.Clock.GetTimestamp();

        await cast.Mona.RenameAsync(shown[1].Id, "Last frame");
        IAsyncDisposable[] watches = await Dispatcher.CreateDefault().InvokeAsync(() => Task.WhenAll(shown.Select(task => feed.Start(new ReadItem(task, readAt), signal.SignalAsync).Watch)));

        Assert.Equal(1, network.CountSent($"\"target\":\"{LiveUpdateMessages.WATCH_ALL}\""));
        await signal.WaitAsync();
        await signal.HearAsync(() => cast.Mona.RenameAsync(shown[2].Id, "First frame"));
        foreach (IAsyncDisposable watch in watches)
            await watch.DisposeAsync();
    }

    [Fact]
    public async Task Without_a_Redis_address_a_change_stays_on_its_own_web_container()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAsync(postgres);
        HasanaServer second = workspace.AddServer();

        await (await ChangeWatchedOnAsync(workspace, second)).AssertNoneAsync();
    }

    [Fact]
    public async Task A_message_carries_only_the_identity_of_the_changed_item()
    {
        await using HubConnection connection = _workspace.Server.Connect(_omar.Browser);
        TaskCompletionSource<JsonElement> received = new(TaskCreationOptions.RunContinuationsAsynchronously);
        connection.On<JsonElement>(LiveUpdateMessages.CHANGED, received.SetResult);
        await connection.StartAsync(Ct);
        await connection.InvokeAsync(LiveUpdateMessages.WATCH, new LiveItem(LiveItemKind.Project, _project), Ct);

        await _mona.QuickAddAsync(_project, "Sketch the hero");

        JsonElement message = await received.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);
        Assert.Equal(["id", "kind"], message.EnumerateObject().Select(property => property.Name.ToLowerInvariant()).Order());
        Assert.Equal(_project, message.GetProperty("id").GetInt64());
    }

    [Fact]
    public async Task A_change_to_a_task_in_two_projects_reaches_a_member_watching_the_second_project()
    {
        long second = await _mona.CreateProjectAsync("Ideas", _art);
        long task = await _mona.QuickAddAsync(_project, "Sketch the hero");
        await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = task, ProjectId = second }, Ct);
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(new LiveItem(LiveItemKind.Project, second), signal.SignalAsync);

        await _mona.Tasks.RenameTaskAsync(new TaskRenameForm { TaskId = task, Name = "Paint the hero" }, Ct);
        await signal.WaitAsync();

        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = WorkStatus.InProgress }, Ct);
        await signal.WaitAsync();

        await _mona.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = task, PersonId = _omar.Id }, Ct);
        await signal.WaitAsync();
    }

    [Fact]
    public async Task Changing_only_required_reviewers_reaches_a_member_watching_the_project()
    {
        TestWorkspace.Member lead = await _workspace.AddPersonToAsync("Art Lead", (_art, TeamRole.Lead));
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(new LiveItem(LiveItemKind.Project, _project), signal.SignalAsync);

        await lead.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = _project, RequiredReviewerIds = [_omar.Id] }, Ct);
        await signal.WaitAsync();

        await lead.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = _project, RequiredReviewerIds = [] }, Ct);
        await signal.WaitAsync();
    }

    [Fact]
    public async Task Removing_someone_who_is_no_member_of_a_team_reaches_nobody()
    {
        long secret = await _mona.CreateProjectAsync("Secret release", (_art, ItemVisibility.Private));
        TestWorkspace.Member outsider = await _workspace.AddPersonAsync("Noor Al-Saud");
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_mona.Browser).WatchAsync(new LiveItem(LiveItemKind.Project, secret), signal.SignalAsync);
        await signal.DrainAsync();

        await _workspace.Admin.Teams.RemoveMemberAsync(_art, outsider.Id, Ct);
        await signal.AssertNoneAsync();
        await _workspace.Admin.Teams.RemoveMemberAsync(_art, _omar.Id, Ct);
        await signal.WaitAsync();
    }

    [Fact]
    public async Task Creating_projects_tasks_and_teams_never_publishes_zero_ids()
    {
        RecordingChangePublisher publisher = new();
        await using TestWorkspace workspace = await TestWorkspace.StartAsync(postgres, HasanaServer.Changes(publisher));
        long art = await workspace.CreateTeamAsync("Art");
        TestWorkspace.Member mona = await workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        long project = await mona.CreateProjectAsync("Spring release", art);
        long task = await mona.QuickAddAsync(project, "Sketch the hero");
        await mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = task, Name = "Pose" }, Ct);

        await publisher.WaitForAsync(items =>
            items.Contains(new LiveItem(LiveItemKind.Project, project))
            && items.Contains(new LiveItem(LiveItemKind.Task, task)), Ct);

        Assert.DoesNotContain(publisher.Items, item => item.Id == 0 && item.Kind != LiveItemKind.ProjectList);
    }

    [Fact]
    public async Task Changing_a_grandchild_reaches_a_member_watching_the_second_project_of_its_grandparent()
    {
        long second = await _mona.CreateProjectAsync("Ideas", _art);
        long parent = await _mona.QuickAddAsync(_project, "Sketch the hero");
        long subtask = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = parent, Name = "Pose" }, Ct);
        long grandchild = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = subtask, Name = "Hand" }, Ct);
        await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = parent, ProjectId = second }, Ct);
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(new LiveItem(LiveItemKind.Project, second), signal.SignalAsync);

        await _mona.Tasks.RenameTaskAsync(new TaskRenameForm { TaskId = grandchild, Name = "Left hand" }, Ct);

        await signal.WaitAsync();
    }

    [Fact]
    public async Task Changing_homes_or_non_project_sight_on_a_grandparent_reaches_a_watcher_of_its_grandchild()
    {
        long second = await _mona.CreateProjectAsync("Ideas", _art);
        long legal = await _workspace.CreateTeamAsync("Legal");
        TestWorkspace.Member outsider = await _workspace.AddPersonToAsync("Rami Khoury", (legal, TeamRole.Lead));
        long parent = await _mona.QuickAddAsync(_project, "Sketch the hero");
        long subtask = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = parent, Name = "Pose" }, Ct);
        long grandchild = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = subtask, Name = "Hand" }, Ct);
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(new LiveItem(LiveItemKind.Task, grandchild), signal.SignalAsync);

        await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = parent, ProjectId = second }, Ct);
        await signal.WaitAsync();

        await _mona.Homes.RemoveHomeAsync(new RemoveHomeForm { TaskId = parent, ProjectId = second }, Ct);
        await signal.WaitAsync();

        await _mona.AssignTeamAsync(parent, legal);
        await signal.WaitAsync();

        await outsider.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = parent, PersonId = outsider.Id, TeamId = legal }, Ct);
        await signal.WaitAsync();

        await outsider.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = parent, PersonId = _omar.Id, TeamId = _art }, Ct);
        await signal.WaitAsync();

        await _omar.Followers.FollowTaskAsync(parent, Ct);
        await signal.WaitAsync();

        await _omar.Followers.UnfollowTaskAsync(parent, Ct);
        await signal.WaitAsync();
    }

    [Theory]
    [InlineData(LiveItemKind.Task)]
    [InlineData(LiveItemKind.Project)]
    [InlineData(LiveItemKind.ProjectFields)]
    [InlineData(LiveItemKind.ProjectTags)]
    public async Task What_a_member_can_no_longer_read_is_refused_on_the_connection_that_watched_it(LiveItemKind kind)
    {
        long hidden = await _mona.Projects.CreateProjectAsync(new NewProjectForm { Name = "Budget", TeamId = _art, Visibility = ItemVisibility.Private }, Ct);
        LiveItem item = new(kind, kind == LiveItemKind.Task ? await _mona.QuickAddAsync(hidden, "Agree the budget") : hidden);
        TestWorkspace.Member outsider = await _workspace.AddPersonAsync("Rami Khoury");
        await using HubConnection connection = _workspace.Server.Connect(outsider.Browser);
        await connection.StartAsync(Ct);
        await Assert.ThrowsAsync<HubException>(() => connection.InvokeAsync(LiveUpdateMessages.WATCH, item, Ct));

        await _mona.Projects.AddMemberAsync(new ProjectMemberForm { ProjectId = hidden, PersonId = outsider.Id }, Ct);
        await connection.InvokeAsync(LiveUpdateMessages.WATCH, item, Ct);
        await _mona.Projects.RemoveMemberAsync(new ProjectMemberForm { ProjectId = hidden, PersonId = outsider.Id }, Ct);

        await Assert.ThrowsAsync<HubException>(() => connection.InvokeAsync(LiveUpdateMessages.WATCH, item, Ct));
    }

    [Fact]
    public async Task Several_items_are_asked_for_without_waiting_for_the_first_to_be_answered()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartIsolatedAsync(postgres);
        ArtCast cast = await ArtCast.StartAsync(workspace);
        long project = await cast.Mona.CreateProjectAsync("Spring release", cast.ArtId);
        long first = await cast.Mona.QuickAddAsync(project, "Sketch the hero");
        long second = await cast.Mona.QuickAddAsync(project, "Ink the hero");
        BreakableNetwork network = new();
        IChangeFeed feed = workspace.Server.ChangeFeedThrough(cast.Mona.Browser, network);
        await using IAsyncDisposable open = await feed.WatchAsync(new LiveItem(LiveItemKind.Drafts, cast.Mona.Id), () => Task.CompletedTask);
        await using HasanaDbContext db = workspace.OpenDatabase();
        await using IDbContextTransaction held = await db.Database.BeginTransactionAsync(Ct);
        await db.Database.ExecuteSqlAsync($"LOCK TABLE tasks IN ACCESS EXCLUSIVE MODE", Ct);

        Task<IAsyncDisposable>[] watches = [.. new[] { first, second }.Select(taskId => feed.WatchAsync(new LiveItem(LiveItemKind.Task, taskId), () => Task.CompletedTask))];
        await network.WaitForSentAsync($"\"id\":{first}", $"\"id\":{second}").WaitAsync(TimeSpan.FromSeconds(20), Ct);

        Assert.DoesNotContain(watches, watch => watch.IsCompleted);
        await held.CommitAsync(Ct);
        foreach (IAsyncDisposable watch in await Task.WhenAll(watches))
            await watch.DisposeAsync();
    }

    [Fact]
    public async Task An_outsider_losing_sight_of_a_project_receives_live_updates_and_is_then_refused()
    {
        long parentTeam = await _workspace.CreateTeamAsync("Product");
        long subTeam = await _workspace.CreateTeamAsync("Mobile", parentTeam);
        long otherTeam = await _workspace.CreateTeamAsync("Other");
        TestWorkspace.Member outsider = await _workspace.AddPersonToAsync("Rami Khoury", (otherTeam, TeamRole.Member));
        ITeamService adminTeams = _workspace.Server.Api<ITeamService>(_workspace.Admin.Browser);

        await AssertLostSightAsync(new LostSightCase(_project, outsider, () =>
            _mona.Projects.SetVisibilityAsync(new ProjectVisibilityForm { ProjectId = _project, Visibility = ItemVisibility.Private }, Ct)));

        await _mona.Projects.AddMemberAsync(new ProjectMemberForm { ProjectId = _project, PersonId = outsider.Id }, Ct);
        await AssertLostSightAsync(new LostSightCase(_project, outsider, () =>
            _mona.Projects.RemoveMemberAsync(new ProjectMemberForm { ProjectId = _project, PersonId = outsider.Id }, Ct)));

        TestWorkspace.Member subLead = await _workspace.AddPersonToAsync("Tariq Nassar", (subTeam, TeamRole.Lead));
        long teamPrivate = await subLead.Projects.CreateProjectAsync(new NewProjectForm { Name = "Roadmap", TeamId = subTeam, Visibility = ItemVisibility.Private }, Ct);
        await adminTeams.SetMemberAsync(new MembershipForm { TeamId = parentTeam, PersonId = outsider.Id, Role = TeamRole.Lead }, Ct);
        await AssertLostSightAsync(new LostSightCase(teamPrivate, outsider, () =>
            adminTeams.RemoveMemberAsync(parentTeam, outsider.Id, Ct)));
    }

    [Fact]
    public async Task Changing_a_project_s_visibility_or_members_reaches_the_project_list_and_the_project()
    {
        long legal = await _workspace.CreateTeamAsync("Legal");
        TestWorkspace.Member outsider = await _workspace.AddPersonToAsync("Rami Khoury", (legal, TeamRole.Lead));
        ChangeSignal listSignal = new();
        ChangeSignal projectSignal = new();
        IChangeFeed feed = _workspace.Server.ChangeFeed(_omar.Browser);
        await using IAsyncDisposable listWatch = await feed.WatchAsync(LiveItem.ProjectList, listSignal.SignalAsync);
        await using IAsyncDisposable projectWatch = await feed.WatchAsync(new LiveItem(LiveItemKind.Project, _project), projectSignal.SignalAsync);

        await _mona.Projects.SetVisibilityAsync(new ProjectVisibilityForm { ProjectId = _project, Visibility = ItemVisibility.Private }, Ct);
        await listSignal.WaitAsync();
        await projectSignal.WaitAsync();

        await _mona.Projects.AddMemberAsync(new ProjectMemberForm { ProjectId = _project, PersonId = outsider.Id }, Ct);
        await listSignal.WaitAsync();
        await projectSignal.WaitAsync();

        await _mona.Projects.RemoveMemberAsync(new ProjectMemberForm { ProjectId = _project, PersonId = outsider.Id }, Ct);
        await listSignal.WaitAsync();
        await projectSignal.WaitAsync();
    }

    [Fact]
    public async Task Team_changes_reach_the_project_list_and_private_projects_in_that_team_tree()
    {
        long parentTeam = await _workspace.CreateTeamAsync("Product");
        long subTeam = await _workspace.CreateTeamAsync("Mobile", parentTeam);
        TestWorkspace.Member lead = await _workspace.AddPersonToAsync("Tariq Nassar", (subTeam, TeamRole.Lead));
        TestWorkspace.Member outsider = await _workspace.AddPersonToAsync("NadiaMansour", (_art, TeamRole.Member));
        long privateProject = await lead.Projects.CreateProjectAsync(new NewProjectForm { Name = "Roadmap", TeamId = subTeam, Visibility = ItemVisibility.Private }, Ct);
        ChangeSignal listSignal = new();
        ChangeSignal projectSignal = new();
        IChangeFeed feed = _workspace.Server.ChangeFeed(lead.Browser);
        await using IAsyncDisposable listWatch = await feed.WatchAsync(LiveItem.ProjectList, listSignal.SignalAsync);
        await using IAsyncDisposable projectWatch = await feed.WatchAsync(new LiveItem(LiveItemKind.Project, privateProject), projectSignal.SignalAsync);

        await _workspace.Server.Api<ITeamService>(_workspace.Admin.Browser).SetMemberAsync(new MembershipForm { TeamId = parentTeam, PersonId = outsider.Id, Role = TeamRole.Member }, Ct);
        await listSignal.WaitAsync();
        await projectSignal.WaitAsync();

        await _workspace.Server.Api<ITeamService>(_workspace.Admin.Browser).SetMemberAsync(new MembershipForm { TeamId = parentTeam, PersonId = outsider.Id, Role = TeamRole.Dispatcher }, Ct);
        await listSignal.WaitAsync();
        await projectSignal.WaitAsync();

        await _workspace.Server.Api<ITeamService>(_workspace.Admin.Browser).RemoveMemberAsync(parentTeam, outsider.Id, Ct);
        await listSignal.WaitAsync();
        await projectSignal.WaitAsync();

        await _workspace.Server.Api<ITeamService>(_workspace.Admin.Browser).MoveTeamAsync(new MoveTeamForm { TeamId = subTeam, ParentId = _art }, Ct);
        await listSignal.WaitAsync();
        await projectSignal.WaitAsync();
    }

    [Fact]
    public async Task Handing_a_task_over_to_another_project_reaches_members_watching_its_subtasks()
    {
        long second = await _mona.CreateProjectAsync("Ideas", _art);
        long parent = await _mona.QuickAddAsync(_project, "Sketch the hero");
        long subtask = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = parent, Name = "Pose" }, Ct);
        long grandchild = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = subtask, Name = "Hand" }, Ct);
        await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = parent, ProjectId = second }, Ct);
        ChangeSignal subtaskSignal = new();
        ChangeSignal grandchildSignal = new();
        IChangeFeed feed = _workspace.Server.ChangeFeed(_omar.Browser);
        await using IAsyncDisposable subtaskWatch = await feed.WatchAsync(new LiveItem(LiveItemKind.Task, subtask), subtaskSignal.SignalAsync);
        await using IAsyncDisposable grandchildWatch = await feed.WatchAsync(new LiveItem(LiveItemKind.Task, grandchild), grandchildSignal.SignalAsync);

        await _mona.Homes.RemoveHomeAsync(new RemoveHomeForm { TaskId = parent, ProjectId = _project }, Ct);

        await subtaskSignal.WaitAsync();
        await grandchildSignal.WaitAsync();
    }

    [Fact]
    public async Task One_watcher_that_fails_does_not_keep_others_from_being_told()
    {
        ChangeSignal secondSignal = new();
        IChangeFeed feed = _workspace.Server.ChangeFeed(_omar.Browser);
        await using IAsyncDisposable failingWatch = await feed.WatchAsync(new LiveItem(LiveItemKind.Project, _project), () => throw new InvalidOperationException("Watcher failed"));
        await using IAsyncDisposable workingWatch = await feed.WatchAsync(new LiveItem(LiveItemKind.Project, _project), secondSignal.SignalAsync);

        await _mona.QuickAddAsync(_project, "Sketch the hero");

        await secondSignal.WaitAsync();
    }

    [Fact]
    public async Task Watching_succeeds_when_no_transport_reaches_the_hub()
    {
        IChangeFeed feed = _workspace.Server.ChangeFeedWithoutTransport(_omar.Browser);

        await using IAsyncDisposable watch = await feed.WatchAsync(new LiveItem(LiveItemKind.Project, _project), new ChangeSignal().SignalAsync);
    }

    [Fact]
    public async Task Watching_succeeds_when_the_connection_drops_once_started()
    {
        IChangeFeed feed = _workspace.Server.ChangeFeedDroppingAfterStart(_omar.Browser);

        await using IAsyncDisposable watch = await feed.WatchAsync(new LiveItem(LiveItemKind.Project, _project), new ChangeSignal().SignalAsync);
    }

    [Theory]
    [MemberData(nameof(ChangeReachCases))]
    public async Task Each_kind_of_change_reaches_the_screens_that_show_it(ChangeKind kind)
    {
        long secondProject = await _mona.CreateProjectAsync("Second", _art);
        long task = await _mona.QuickAddAsync(_project, "Base task");
        long subtask = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = task, Name = "Sub" }, Ct);
        await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = task, ProjectId = secondProject }, Ct);

        long parentTeam = await _workspace.CreateTeamAsync("Parent");
        long subTeam = await _workspace.CreateTeamAsync("Sub", parentTeam);
        long otherTeam = await _workspace.CreateTeamAsync("Other");
        TestWorkspace.Member subLead = await _workspace.AddPersonToAsync("Sub Lead", (subTeam, TeamRole.Lead));
        TestWorkspace.Member outsider = await _workspace.AddPersonToAsync("Outsider", (otherTeam, TeamRole.Member));
        long privateProject = await subLead.Projects.CreateProjectAsync(new NewProjectForm { Name = "Secret", TeamId = subTeam, Visibility = ItemVisibility.Private }, Ct);
        long intakeTeam = await _workspace.CreateTeamAsync("Intake");

        ChangeCase testCase = await DescribeAsync(new ChangeSetup(kind, secondProject, task, subtask, parentTeam, subTeam, subLead, outsider, privateProject, intakeTeam));
        IChangeFeed feed = _workspace.Server.ChangeFeed(testCase.Watcher.Browser);
        List<(IAsyncDisposable Watch, ChangeSignal Signal)> watches = new();
        foreach (LiveItem item in testCase.Expected)
        {
            ChangeSignal signal = new();
            watches.Add((await feed.WatchAsync(item, signal.SignalAsync), signal));
        }

        try
        {
            await testCase.Act();

            foreach ((_, ChangeSignal signal) in watches)
                await signal.WaitAsync();
        }
        finally
        {
            foreach ((IAsyncDisposable watch, _) in watches)
                await watch.DisposeAsync();
        }
    }

    public static TheoryData<ChangeKind> ChangeReachCases()
    {
        TheoryData<ChangeKind> data = new();
        foreach (ChangeKind kind in Enum.GetValues<ChangeKind>())
            data.Add(kind);

        return data;
    }

    private async Task AssertLostSightAsync(LostSightCase testCase)
    {
        ChangeSignal listSignal = new();
        ChangeSignal projectSignal = new();
        IChangeFeed feed = _workspace.Server.ChangeFeed(testCase.Outsider.Browser);
        await using IAsyncDisposable listWatch = await feed.WatchAsync(LiveItem.ProjectList, listSignal.SignalAsync);
        await using IAsyncDisposable projectWatch = await feed.WatchAsync(new LiveItem(LiveItemKind.Project, testCase.ProjectId), projectSignal.SignalAsync);

        await testCase.Revoke();

        await listSignal.WaitAsync();
        await projectSignal.WaitAsync();
        Assert.DoesNotContain(await testCase.Outsider.Projects.GetProjectsAsync(Ct), project => project.Id == testCase.ProjectId);
        RefusedException refusal = await Assert.ThrowsAsync<RefusedException>(() => testCase.Outsider.Projects.GetProjectAsync(new ProjectQuery { ProjectId = testCase.ProjectId }, Ct));
        Assert.Equal(Refusal.UnknownProject, refusal.Reason);
    }

    private async Task<ChangeCase> DescribeAsync(ChangeSetup setup)
    {
        ITeamService adminTeams = _workspace.Server.Api<ITeamService>(_workspace.Admin.Browser);
        LiveItem[] taskAndBothProjects = [new(LiveItemKind.Task, setup.Task), new(LiveItemKind.Project, _project), new(LiveItemKind.Project, setup.SecondProject)];

        switch (setup.Kind)
        {
            case ChangeKind.ProjectCreated:
                return new(_omar, [LiveItem.ProjectList], () => _mona.CreateProjectAsync("Third", _art));
            case ChangeKind.ProjectVisibilityChanged:
                return new(_omar, [LiveItem.ProjectList, new(LiveItemKind.Project, _project)],
                    () => _mona.Projects.SetVisibilityAsync(new ProjectVisibilityForm { ProjectId = _project, Visibility = ItemVisibility.Private }, Ct));
            case ChangeKind.ProjectMemberAdded:
                return new(_omar, [LiveItem.ProjectList, new(LiveItemKind.Project, _project)],
                    () => _mona.Projects.AddMemberAsync(new ProjectMemberForm { ProjectId = _project, PersonId = setup.Outsider.Id }, Ct));
            case ChangeKind.ProjectMemberRemoved:
                await _mona.Projects.AddMemberAsync(new ProjectMemberForm { ProjectId = _project, PersonId = setup.Outsider.Id }, Ct);
                return new(_omar, [LiveItem.ProjectList, new(LiveItemKind.Project, _project)],
                    () => _mona.Projects.RemoveMemberAsync(new ProjectMemberForm { ProjectId = _project, PersonId = setup.Outsider.Id }, Ct));
            case ChangeKind.ProjectRequiredReviewer:
                TestWorkspace.Member artLead = await _workspace.AddPersonToAsync("Art Lead", (_art, TeamRole.Lead));
                return new(_omar, [new(LiveItemKind.Project, _project)],
                    () => artLead.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = _project, RequiredReviewerIds = [_omar.Id] }, Ct));
            case ChangeKind.SectionAdded:
                return new(_omar, [new(LiveItemKind.Project, _project)],
                    () => _mona.Projects.AddSectionAsync(new NewSectionForm { ProjectId = _project, Name = "Done" }, Ct));
            case ChangeKind.FieldCreated:
                return new(_omar, [new(LiveItemKind.ProjectFields, _project)],
                    () => _mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = _project, Name = "Priority" }, Ct));
            case ChangeKind.TagCreated:
                return new(_omar, [new(LiveItemKind.ProjectTags, _project)],
                    () => _mona.Tags.CreateTagAsync(new NewProjectTagForm { ProjectId = _project, Name = "Hot" }, Ct));
            case ChangeKind.TaskRenamedInTwoProjects:
                return new(_omar, taskAndBothProjects,
                    () => _mona.Tasks.RenameTaskAsync(new TaskRenameForm { TaskId = setup.Task, Name = "Renamed" }, Ct));
            case ChangeKind.TaskStatusChanged:
                return new(_omar, taskAndBothProjects,
                    () => _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = setup.Task, Status = WorkStatus.InProgress }, Ct));
            case ChangeKind.TaskAssigneeChanged:
                return new(_omar, taskAndBothProjects,
                    () => _mona.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = setup.Task, PersonId = _omar.Id }, Ct));
            case ChangeKind.TaskHomeAdded:
                long thirdProject = await _mona.CreateProjectAsync("Third", _art);
                return new(_omar, [new(LiveItemKind.Task, setup.Task), new(LiveItemKind.Task, setup.Subtask), new(LiveItemKind.Project, thirdProject)],
                    () => _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = setup.Task, ProjectId = thirdProject }, Ct));
            case ChangeKind.TaskHomeRemoved:
                return new(_omar, [new(LiveItemKind.Task, setup.Task), new(LiveItemKind.Task, setup.Subtask), new(LiveItemKind.Project, setup.SecondProject)],
                    () => _mona.Homes.RemoveHomeAsync(new RemoveHomeForm { TaskId = setup.Task, ProjectId = setup.SecondProject }, Ct));
            case ChangeKind.SubtaskAdded:
                return new(_omar, taskAndBothProjects,
                    () => _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = setup.Task, Name = "Another sub" }, Ct));
            case ChangeKind.SubtaskSectionAdded:
                return new(_omar, [new(LiveItemKind.Task, setup.Task)],
                    () => _mona.SubtaskSections.AddSectionAsync(new NewSubtaskSectionForm { TaskId = setup.Task, Name = "Steps" }, Ct));
            case ChangeKind.TaskAssignedToTeam:
                return new(_omar, [.. taskAndBothProjects, new(LiveItemKind.Intake, setup.IntakeTeam)],
                    () => _mona.AssignTeamAsync(setup.Task, setup.IntakeTeam));
            case ChangeKind.TaskHandedOver:
                return new(_omar, [new(LiveItemKind.Task, setup.Task), new(LiveItemKind.Task, setup.Subtask), new(LiveItemKind.Project, _project), new(LiveItemKind.Project, setup.SecondProject)],
                    () => _mona.Homes.RemoveHomeAsync(new RemoveHomeForm { TaskId = setup.Task, ProjectId = _project }, Ct));
            case ChangeKind.CommentAdded:
                return new(_omar, [new(LiveItemKind.Task, setup.Task)],
                    () => _workspace.Server.Api<ICommentService>(_mona.Browser).AddCommentAsync(new NewCommentForm { TaskId = setup.Task, Body = "Note" }, Ct));
            case ChangeKind.ReviewRequested:
                return new(_omar, [new(LiveItemKind.Task, setup.Task), new(LiveItemKind.Task, setup.Subtask)],
                    () => _mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = setup.Task, Deliverables = [new DeliverableForm { ReviewerIds = [_omar.Id] }] }, Ct));
            case ChangeKind.DecisionRequested:
                return new(_omar, [new(LiveItemKind.Task, setup.Task), new(LiveItemKind.Task, setup.Subtask)],
                    () => _workspace.Server.Api<IDecisionRequestService>(_mona.Browser).AskAsync(new DecisionRequestForm
                    {
                        TaskId = setup.Task,
                        DeciderId = _omar.Id,
                        Question = "Ship it?",
                        Options = [new DecisionOptionForm { Name = "Yes" }, new DecisionOptionForm { Name = "Wait" }],
                    }, Ct));
            case ChangeKind.FollowerAdded:
                return new(_omar, [new(LiveItemKind.Task, setup.Task), new(LiveItemKind.Task, setup.Subtask)],
                    () => _omar.Followers.FollowTaskAsync(setup.Task, Ct));
            case ChangeKind.TeamMemberAdded:
                return new(setup.SubLead, [LiveItem.ProjectList, new(LiveItemKind.Project, setup.PrivateProject)],
                    () => adminTeams.SetMemberAsync(new MembershipForm { TeamId = setup.ParentTeam, PersonId = setup.Outsider.Id, Role = TeamRole.Lead }, Ct));
            case ChangeKind.TeamMemberRoleChanged:
                await adminTeams.SetMemberAsync(new MembershipForm { TeamId = setup.ParentTeam, PersonId = setup.Outsider.Id, Role = TeamRole.Member }, Ct);
                return new(setup.SubLead, [LiveItem.ProjectList, new(LiveItemKind.Project, setup.PrivateProject)],
                    () => adminTeams.SetMemberAsync(new MembershipForm { TeamId = setup.ParentTeam, PersonId = setup.Outsider.Id, Role = TeamRole.Dispatcher }, Ct));
            case ChangeKind.TeamMemberRemoved:
                await adminTeams.SetMemberAsync(new MembershipForm { TeamId = setup.ParentTeam, PersonId = setup.Outsider.Id, Role = TeamRole.Member }, Ct);
                return new(setup.SubLead, [LiveItem.ProjectList, new(LiveItemKind.Project, setup.PrivateProject)],
                    () => adminTeams.RemoveMemberAsync(setup.ParentTeam, setup.Outsider.Id, Ct));
            case ChangeKind.TeamMoved:
                return new(setup.SubLead, [LiveItem.ProjectList, new(LiveItemKind.Project, setup.PrivateProject)],
                    () => adminTeams.MoveTeamAsync(new MoveTeamForm { TeamId = setup.SubTeam, ParentId = _art }, Ct));
            default:
                throw new ArgumentOutOfRangeException(nameof(setup.Kind));
        }
    }

    /// <summary>Has a member of <paramref name="workspace" /> add a task in a project that another member watches through <paramref name="second" />; the watcher's signal.</summary>
    private static async Task<ChangeSignal> ChangeWatchedOnAsync(TestWorkspace workspace, HasanaServer second)
    {
        long art = await workspace.CreateTeamAsync("Art");
        TestWorkspace.Member mona = await workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        TestWorkspace.Member omar = await workspace.AddPersonToAsync("Omar Haddad", (art, TeamRole.Member));
        long project = await mona.CreateProjectAsync("Spring release", art);
        ChangeSignal signal = new();
        await second.ChangeFeed(omar.Browser).WatchAsync(new LiveItem(LiveItemKind.Project, project), signal.SignalAsync);

        await mona.QuickAddAsync(project, "Sketch the hero");
        return signal;
    }

    private sealed record ChangeCase(TestWorkspace.Member Watcher, LiveItem[] Expected, Func<Task> Act);

    public enum ChangeKind
    {
        ProjectCreated,
        ProjectVisibilityChanged,
        ProjectMemberAdded,
        ProjectMemberRemoved,
        ProjectRequiredReviewer,
        SectionAdded,
        FieldCreated,
        TagCreated,
        TaskRenamedInTwoProjects,
        TaskStatusChanged,
        TaskAssigneeChanged,
        TaskHomeAdded,
        TaskHomeRemoved,
        SubtaskAdded,
        SubtaskSectionAdded,
        TaskAssignedToTeam,
        TaskHandedOver,
        CommentAdded,
        ReviewRequested,
        DecisionRequested,
        FollowerAdded,
        TeamMemberAdded,
        TeamMemberRoleChanged,
        TeamMemberRemoved,
        TeamMoved,
    }

    private sealed record ChangeSetup(
        ChangeKind Kind,
        long SecondProject,
        long Task,
        long Subtask,
        long ParentTeam,
        long SubTeam,
        TestWorkspace.Member SubLead,
        TestWorkspace.Member Outsider,
        long PrivateProject,
        long IntakeTeam);

    private sealed record LostSightCase(long ProjectId, TestWorkspace.Member Outsider, Func<Task> Revoke);
}
