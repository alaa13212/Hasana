using Hasana.Application.Pins;
using Hasana.Application.Activity;
using Hasana.Application.Agents;
using Hasana.Application.Comments;
using Hasana.Application.Deletion;
using Hasana.Application.Inbox;
using Hasana.Application.Intake;
using Hasana.Application.Likes;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Inbox;
using Hasana.Domain.Likes;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Server.Apis.Tests.Extensions;
using Hasana.Server.Client.LiveUpdates;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

/// <summary>Likes of tasks, comments on tasks and Status updates.</summary>
public sealed class LikeTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _omar = null!;
    private TestWorkspace.Member _guest = null!;
    private long _art;
    private long _project;
    private long _task;

    /// <summary>Mona leads Art, Huda is a Guest in it, and Omar is in no team.</summary>
    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Lead));
        _guest = await _workspace.AddPersonToAsync("Huda Karim", (_art, TeamRole.Guest));
        _omar = await _workspace.AddPersonAsync("Omar Haddad");
        _project = await _mona.CreateProjectAsync("Spring release", _art);
        _task = await _mona.QuickAddAsync(_project, "Sketch the hero");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Whoever_reads_a_task_likes_it_once_their_own_and_as_a_guest_too_and_takes_it_back()
    {
        foreach (TestWorkspace.Member member in new[] { _omar, _mona, _guest, _guest })
            await LikeAsync(member, Of(_task));

        LikesView seen = (await _omar.Tasks.GetTaskAsync(_task, Ct)).Likes;
        Assert.Equal((3, true), (seen.Count, seen.IsLiked));
        Assert.Equal(["Huda Karim", "Mona Al-Saud", "Omar Haddad"], seen.Names);

        await UnlikeAsync(_omar, Of(_task));
        await UnlikeAsync(_omar, Of(_task));

        LikesView after = (await _omar.Tasks.GetTaskAsync(_task, Ct)).Likes;
        Assert.False(after.IsLiked);
        Assert.Equal(["Huda Karim", "Mona Al-Saud"], after.Names);
    }

    [Fact]
    public async Task A_projects_rows_and_the_rows_of_its_subtasks_carry_their_likes()
    {
        long subtask = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = _task, Name = "Ink" }, Ct);
        await LikeAsync(_omar, Of(_task));
        await LikeAsync(_mona, Of(subtask));

        ProjectDetail project = await _omar.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _project }, Ct);

        TaskRow row = project.Sections.SelectMany(section => section.Tasks).Single(task => task.Id == _task);
        Assert.Equal((1, true), (row.Likes.Count, row.Likes.IsLiked));
        TaskRow below = Assert.Single((await _omar.Tasks.GetTaskAsync(_task, Ct)).Subtasks);
        Assert.False(below.Likes.IsLiked);
        Assert.Equal(["Mona Al-Saud"], below.Likes.Names);
    }

    [Fact]
    public async Task People_who_read_a_Private_project_at_the_same_moment_each_see_their_own_likes_and_rights_and_a_stranger_is_refused()
    {
        long secret = await _mona.CreateProjectAsync("Secret", (_art, ItemVisibility.Private));
        long task = await _mona.QuickAddAsync(secret, "Plan the launch");
        await _mona.Projects.AddMemberAsync(new ProjectMemberForm { ProjectId = secret, PersonId = _guest.Id }, Ct);
        await _mona.Pins.PinAsync(NewPinForm.OfProject(secret), Ct);
        await LikeAsync(_mona, Of(task));

        await Task.WhenAll(Enumerable.Range(0, 8).SelectMany(_ => new[] { AssertReadsAsync(_mona, true), AssertReadsAsync(_guest, false), AssertRefusedAsync() }));

        async Task AssertReadsAsync(TestWorkspace.Member member, bool isMona)
        {
            ProjectDetail read = await member.Projects.GetProjectAsync(new ProjectQuery { ProjectId = secret }, Ct);
            LikesView likes = Assert.Single(read.Sections.SelectMany(section => section.Tasks)).Likes;
            Assert.Equal((1, isMona, isMona, isMona), (likes.Count, likes.IsLiked, read.IsPinned, read.CanEdit));
        }

        Task AssertRefusedAsync() => TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => _omar.Projects.GetProjectAsync(new ProjectQuery { ProjectId = secret }, Ct));
    }

    [Fact]
    public async Task A_comment_is_liked_shows_no_likes_while_deleted_and_has_them_again_when_restored()
    {
        long comment = await CommentAsync(_mona);
        await LikeAsync(_guest, (LikedKind.Comment, comment));
        await LikeAsync(_mona, (LikedKind.Comment, comment));

        Assert.Equal(["Huda Karim", "Mona Al-Saud"], (await ReadCommentAsync(_omar)).Likes!.Names);

        await Comments(_mona).DeleteCommentAsync(comment, Ct);
        Assert.Null((await ReadCommentAsync(_mona)).Likes);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownComment, () => LikeAsync(_mona, (LikedKind.Comment, comment)));

        await Comments(_mona).RestoreCommentAsync(comment, Ct);
        LikesView restored = (await ReadCommentAsync(_mona)).Likes!;
        Assert.Equal((2, true), (restored.Count, restored.IsLiked));
        await UnlikeAsync(_mona, (LikedKind.Comment, comment));
        Assert.Equal(["Huda Karim"], (await ReadCommentAsync(_mona)).Likes!.Names);
    }

    [Fact]
    public async Task A_Status_update_is_liked_and_its_comments_take_none()
    {
        long update = await PostUpdateAsync(_project);
        await LikeAsync(_guest, (LikedKind.StatusUpdate, update));
        await LikeAsync(_omar, (LikedKind.StatusUpdate, update));
        await LikeAsync(_omar, (LikedKind.StatusUpdate, update));

        Assert.Equal(["Huda Karim", "Omar Haddad"], (await Updates(_mona).GetStatusUpdatesAsync(_project, Ct)).Latest!.Likes.Names);
        await UnlikeAsync(_omar, (LikedKind.StatusUpdate, update));
        Assert.Equal((1, false), ((await Updates(_omar).GetStatusUpdateAsync(update, Ct)).Likes.Count, (await Updates(_omar).GetStatusUpdateAsync(update, Ct)).Likes.IsLiked));

        IStatusUpdateCommentService comments = _workspace.Server.Api<IStatusUpdateCommentService>(_mona.Browser);
        await comments.AddCommentAsync(new NewStatusUpdateCommentForm { StatusUpdateId = update, Body = "Ready." }, Ct);
        Assert.Null(Assert.Single((await comments.GetCommentsAsync([update], Ct))[update]).Likes);
    }

    [Fact]
    public async Task What_a_person_may_not_read_and_what_takes_no_like_is_refused()
    {
        long secret = await _mona.CreateProjectAsync("Secret", (_art, ItemVisibility.Private));
        long task = await _mona.QuickAddAsync(secret, "Plan the launch");
        long comment = await CommentAsync(_mona, task);
        long update = await PostUpdateAsync(secret);

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => LikeAsync(_omar, Of(task)));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownComment, () => LikeAsync(_omar, (LikedKind.Comment, comment)));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownStatusUpdate, () => LikeAsync(_omar, (LikedKind.StatusUpdate, update)));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownLikedKind, () => LikeAsync(_omar, ((LikedKind)99, _task)));
    }

    [Fact]
    public async Task A_deactivated_person_keeps_their_like_and_name()
    {
        await LikeAsync(_omar, Of(_task));

        await _workspace.Server.Api<IPersonService>(_workspace.Admin.Browser).DeactivateAsync(_omar.Id, Ct);

        Assert.Equal(["Omar Haddad"], (await _mona.Tasks.GetTaskAsync(_task, Ct)).Likes.Names);
    }

    [Fact]
    public async Task A_like_tells_nobody_makes_no_Follower_and_leaves_no_history()
    {
        await _mona.AssignAsync(_task, _mona.Id);
        long comment = await CommentAsync(_mona);
        long update = await PostUpdateAsync(_project);
        Traces before = await ReadTracesAsync();

        await LikeAsync(_omar, Of(_task));
        await LikeAsync(_omar, (LikedKind.Comment, comment));
        await LikeAsync(_omar, (LikedKind.StatusUpdate, update));

        Assert.Equal(before, await ReadTracesAsync());
    }

    [Fact]
    public async Task Merging_a_duplicate_adds_its_likes_to_the_task_that_stays_each_person_once()
    {
        long duplicate = await _mona.QuickAddAsync(_project, "Sketch the hero again");
        await LikeAsync(_omar, Of(_task));
        await LikeAsync(_omar, Of(duplicate));
        await LikeAsync(_guest, Of(duplicate));
        await _mona.AssignTeamAsync(duplicate, _art);

        await _workspace.Server.Api<IIntakeService>(_mona.Browser).MergeAsync(new MergeDuplicateForm { TaskId = duplicate, OriginalId = _task }, Ct);

        Assert.Equal(["Huda Karim", "Omar Haddad"], (await _mona.Tasks.GetTaskAsync(_task, Ct)).Likes.Names);
        Assert.Equal(["Huda Karim", "Omar Haddad"], (await _mona.Tasks.GetTaskAsync(duplicate, Ct)).Likes.Names);
    }

    [Fact]
    public async Task A_restored_task_has_its_likes_again()
    {
        IDeletionService deletion = _workspace.Server.Api<IDeletionService>(_workspace.Admin.Browser);
        await LikeAsync(_omar, Of(_task));

        await deletion.DeleteTaskAsync(_task, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => LikeAsync(_mona, Of(_task)));
        await deletion.RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Task, Id = _task }, Ct);

        Assert.Equal(["Omar Haddad"], (await _mona.Tasks.GetTaskAsync(_task, Ct)).Likes.Names);
    }

    [Fact]
    public async Task Likes_given_twice_at_once_count_once()
    {
        await _workspace.WhileHeldAsync($"SELECT 1 FROM tasks WHERE id = {_task} FOR UPDATE", () => LikeAsync(_omar, Of(_task)), () => LikeAsync(_omar, Of(_task)));

        Assert.Equal(["Omar Haddad"], (await _mona.Tasks.GetTaskAsync(_task, Ct)).Likes.Names);
    }

    [Fact]
    public async Task A_like_given_and_taken_back_reaches_the_open_task_and_the_project_listing_it_and_no_My_Tasks()
    {
        long subtask = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = _task, Name = "Ink" }, Ct);
        await _mona.AssignAsync(subtask, _mona.Id);
        ChangeSignal onTask = new();
        ChangeSignal onProject = new();
        ChangeSignal onMyWork = new();
        IChangeFeed feed = _workspace.Server.ChangeFeed(_mona.Browser);
        await using IAsyncDisposable taskWatch = await feed.WatchAsync(new LiveItem(LiveItemKind.Task, subtask), onTask.SignalAsync);
        await using IAsyncDisposable projectWatch = await feed.WatchAsync(new LiveItem(LiveItemKind.Project, _project), onProject.SignalAsync);
        await using IAsyncDisposable myWorkWatch = await feed.WatchAsync(new LiveItem(LiveItemKind.MyWork, _mona.Id), onMyWork.SignalAsync);

        foreach (Func<TestWorkspace.Member, (LikedKind Kind, long Id), Task> change in new[] { LikeAsync, UnlikeAsync })
        {
            await change(_omar, Of(subtask));
            await onTask.WaitAsync();
            await onProject.WaitAsync();
        }

        await onMyWork.AssertNoneAsync();
    }

    [Fact]
    public async Task A_like_of_a_comment_reaches_its_task_and_one_of_a_Status_update_its_project()
    {
        long comment = await CommentAsync(_mona);
        long update = await PostUpdateAsync(_project);
        ChangeSignal onTask = new();
        ChangeSignal onProject = new();
        IChangeFeed feed = _workspace.Server.ChangeFeed(_mona.Browser);
        await using IAsyncDisposable taskWatch = await feed.WatchAsync(new LiveItem(LiveItemKind.Task, _task), onTask.SignalAsync);
        await using IAsyncDisposable projectWatch = await feed.WatchAsync(new LiveItem(LiveItemKind.Project, _project), onProject.SignalAsync);

        foreach (Func<TestWorkspace.Member, (LikedKind Kind, long Id), Task> change in new[] { LikeAsync, UnlikeAsync })
        {
            await change(_omar, (LikedKind.Comment, comment));
            await onTask.WaitAsync();
            await change(_omar, (LikedKind.StatusUpdate, update));
            await onProject.WaitAsync();
        }
    }

    [Fact]
    public async Task An_agent_reads_the_count_and_names_and_has_no_tool_that_likes()
    {
        long comment = await CommentAsync(_mona);
        long update = await PostUpdateAsync(_project);
        await _mona.AssignAsync(_task, _mona.Id);
        await LikeAsync(_omar, Of(_task));
        await LikeAsync(_guest, Of(_task));
        await LikeAsync(_omar, (LikedKind.Comment, comment));
        await LikeAsync(_guest, (LikedKind.StatusUpdate, update));
        await using McpClient agent = await _workspace.Server.Agents.OpenMcpAsync((await _workspace.Server.Agents.ConnectAsync(_mona.Browser)).AccessToken);

        AgentTask task = await agent.ReadAsync<AgentTask>("get_task", new { taskId = _task });
        AgentProject project = await agent.ReadAsync<AgentProject>("get_project", new { projectId = _project });
        AgentLikes?[] listed =
        [
            Assert.Single((await agent.ReadAsync<AgentPage<AgentTaskRow>>("list_tasks", new { list = new { projectId = _project } })).Items).Likes,
            Assert.Single((await agent.ReadAsync<AgentPage<AgentTaskRow>>("list_tasks", new { list = new { projectId = _project, query = "hero" } })).Items).Likes,
            Assert.Single((await agent.ReadAsync<AgentPage<AgentTaskRow>>("list_my_tasks", new { mine = new { } })).Items).Likes,
        ];

        Assert.All([task.Likes, .. listed], likes =>
        {
            Assert.Equal(2, likes!.Count);
            Assert.Equal(["Huda Karim", "Omar Haddad"], likes.Names);
        });
        Assert.Equal(["Omar Haddad"], Assert.Single(task.Comments.Items).Likes!.Names);
        Assert.Equal(["Huda Karim"], project.LatestStatusUpdate!.Likes!.Names);
        Assert.DoesNotContain(await agent.ListToolsAsync(cancellationToken: Ct), tool => tool.Name.Contains("like", StringComparison.OrdinalIgnoreCase));
    }

    private static (LikedKind Kind, long Id) Of(long taskId) => (LikedKind.Task, taskId);

    private Task LikeAsync(TestWorkspace.Member member, (LikedKind Kind, long Id) item) =>
        Likes(member).SetLikeAsync(new LikeForm { Kind = item.Kind, ItemId = item.Id, IsLiked = true }, Ct);

    private Task UnlikeAsync(TestWorkspace.Member member, (LikedKind Kind, long Id) item) =>
        Likes(member).SetLikeAsync(new LikeForm { Kind = item.Kind, ItemId = item.Id }, Ct);

    private ILikeService Likes(TestWorkspace.Member member) => _workspace.Server.Api<ILikeService>(member.Browser);

    private ICommentService Comments(TestWorkspace.Member member) => _workspace.Server.Api<ICommentService>(member.Browser);

    private IStatusUpdateService Updates(TestWorkspace.Member member) => _workspace.Server.Api<IStatusUpdateService>(member.Browser);

    private Task<long> CommentAsync(TestWorkspace.Member member, long? taskId = null) =>
        Comments(member).AddCommentAsync(new NewCommentForm { TaskId = taskId ?? _task, Body = "Looks good" }, Ct);

    private async Task<CommentView> ReadCommentAsync(TestWorkspace.Member member) => Assert.Single(await Comments(member).GetCommentsAsync(_task, Ct));

    private Task<long> PostUpdateAsync(long projectId) =>
        Updates(_mona).PostAsync(new NewStatusUpdateForm { ProjectId = projectId, Value = StatusUpdateValue.OnTrack, Title = "Week one" }, Ct);

    private async Task<Traces> ReadTracesAsync()
    {
        int told = 0;
        foreach (TestWorkspace.Member member in new[] { _mona, _omar, _guest })
        {
            foreach (InboxQueue queue in Enum.GetValues<InboxQueue>())
                told += (await _workspace.Server.Api<IInboxService>(member.Browser).GetItemsAsync(queue, Ct)).Count;
        }

        return new Traces(told, (await _mona.Tasks.GetTaskAsync(_task, Ct)).Followers.Count,
            (await _workspace.Server.Api<ITaskActivityService>(_mona.Browser).GetActivityAsync(_task, Ct)).Count,
            (await _workspace.Server.Api<IProjectOverviewService>(_mona.Browser).GetActivityAsync(_project, Ct)).Count);
    }

    // ReSharper disable NotAccessedPositionalProperty.Local -- two snapshots are compared whole.
    /// <summary>How many Inbox items, Followers and history entries there are.</summary>
    private sealed record Traces(int Told, int Followers, int Activity, int ProjectActivity);
}
