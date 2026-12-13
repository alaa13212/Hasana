using System.Net;
using System.Text.Json;
using Hasana.Application.Comments;
using Hasana.Application.Reviews;
using Hasana.Application.Sections;
using Hasana.Domain.Reviews;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Projects;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Server.Client.LiveUpdates;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;

namespace Hasana.Server.Apis.Tests;

public sealed class LiveUpdateTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _omar = null!;
    private long _art;
    private long _project;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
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

    [Fact]
    public async Task A_change_is_saved_without_waiting_for_a_publisher_that_never_answers()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAsync(postgres, HasanaServer.HangingPublisher);
        long art = await workspace.CreateTeamAsync("Art");
        TestWorkspace.Member mona = await workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        long project = await mona.CreateProjectAsync("Spring release", art);

        long task = await mona.QuickAddAsync(project, "Sketch the hero").WaitAsync(TimeSpan.FromSeconds(2), Ct);

        Assert.Equal("Sketch the hero", (await mona.Tasks.GetTaskAsync(task, Ct)).Name);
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
}
