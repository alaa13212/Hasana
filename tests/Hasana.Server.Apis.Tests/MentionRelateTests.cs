using Hasana.Application.Comments;
using Hasana.Application.Intake;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Application.Activity;

namespace Hasana.Server.Apis.Tests;

public sealed class MentionRelateTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _omar = null!;
    private long _art;
    private long _engineering;
    private long _project;
    private long _release;
    private long _hero;

    /// <summary>Mona works on Art's projects, Lina leads Engineering, Omar is in no team.</summary>
    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _engineering = await _workspace.CreateTeamAsync("Engineering");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _lina = await _workspace.AddPersonToAsync("Lina Haddad", (_engineering, TeamRole.Lead));
        _omar = await _workspace.AddPersonAsync("Omar Salem");
        _project = await _mona.CreateProjectAsync("Spring release", _art);
        _release = await _mona.QuickAddAsync(_project, "Ship the spring release");
        _hero = await _mona.QuickAddAsync(_project, "Sketch the hero");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Newly_mentioning_a_task_in_a_description_relates_it_once()
    {
        await _mona.DescribeAsync(_release, $"Needs {Mention(_hero)} and {Mention(_hero)}");

        Assert.Equal([_hero], await RelatedIdsAsync(_release));
        Assert.Equal([_release], await RelatedIdsAsync(_hero));
        Assert.Contains(await ActivityAsync(_hero), entry => entry is { Kind: ActivityKind.RelatedTaskAdded, To: "Ship the spring release" });

        await _mona.DescribeAsync(_release, "Nothing left");

        Assert.Equal([_hero], await RelatedIdsAsync(_release));
    }

    [Fact]
    public async Task A_link_taken_off_returns_only_when_the_task_is_mentioned_anew()
    {
        await _mona.DescribeAsync(_release, $"Needs {Mention(_hero)}");
        await UnrelateAsync(_release);

        await _mona.DescribeAsync(_release, $"Still needs {Mention(_hero)}");

        Assert.Empty(await RelatedIdsAsync(_release));
        Assert.Contains($"hasana:task/{_hero}", (await _mona.Tasks.GetTaskAsync(_release, Ct)).Description);

        await _mona.DescribeAsync(_release, "Needs nothing");
        await _mona.DescribeAsync(_release, $"Needs {Mention(_hero)} after all");

        Assert.Equal([_hero], await RelatedIdsAsync(_release));

        await UnrelateAsync(_release);
        await CommentAsync(_mona, (_release, $"Again {Mention(_hero)}"));

        Assert.Equal([_hero], await RelatedIdsAsync(_release));
    }

    [Fact]
    public async Task Posting_a_comment_that_mentions_a_task_relates_it_when_the_writer_may_change_either_task()
    {
        long engineeringProject = await _lina.CreateProjectAsync("Platform", _engineering);
        long platform = await _lina.QuickAddAsync(engineeringProject, "Upgrade the renderer");

        await CommentAsync(_omar, (_release, $"See {Mention(_hero)}"));

        Assert.Empty(await RelatedIdsAsync(_release));

        await CommentAsync(_lina, (_release, $"Waits for {Mention(platform)}"));

        Assert.Equal([platform], await RelatedIdsAsync(_release));
    }

    [Fact]
    public async Task A_comment_relates_only_the_mentioned_tasks_held_by_its_writer_when_they_may_not_change_the_task()
    {
        long cape = await _mona.QuickAddAsync(_project, "Rig the cape");
        await _mona.AssignTeamAsync(_hero, _engineering);

        await CommentAsync(_lina, (_release, $"See {Mention(_hero)} {Mention(cape)}"));

        Assert.Equal([_hero], await RelatedIdsAsync(_release));
    }

    [Fact]
    public async Task Asking_the_requester_about_a_mentioned_task_relates_it()
    {
        await _mona.AssignTeamAsync(_hero, _engineering);

        await _workspace.Server.Api<IIntakeService>(_lina.Browser).AskRequesterAsync(new AskRequesterForm { TaskId = _hero, Question = $"Before {Mention(_release)}?" }, Ct);

        Assert.Equal([_release], await RelatedIdsAsync(_hero));
    }

    [Fact]
    public async Task A_mention_that_may_not_be_linked_stays_plain_and_the_text_is_saved()
    {
        long child = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = _hero, Name = "Pick colours" }, Ct);
        long grandchild = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = child, Name = "Check contrast" }, Ct);
        long secretProject = await _lina.CreateProjectAsync("Reorganisation", (_engineering, ProjectVisibility.Private));
        long secret = await _lina.QuickAddAsync(secretProject, "Merge teams");

        await _mona.DescribeAsync(child, $"{Mention(child)} {Mention(_hero)} {Mention(grandchild)} {Mention(secret)} {Mention(0)}");
        await CommentAsync(_mona, (_hero, $"{Mention(grandchild)} {Mention(secret)}"));

        Assert.Empty(await RelatedIdsAsync(child));
        Assert.Empty(await RelatedIdsAsync(_hero));
        Assert.Contains($"hasana:task/{secret}", (await _mona.Tasks.GetTaskAsync(child, Ct)).Description);
    }

    [Fact]
    public async Task Mentions_past_the_cap_stay_plain()
    {
        await FillAsync(_release, RelatedTask.MAX_PER_TASK - 1);
        long cape = await _mona.QuickAddAsync(_project, "Rig the cape");

        await _mona.DescribeAsync(_release, $"{Mention(_hero)} {Mention(cape)}");

        Assert.Equal(RelatedTask.MAX_PER_TASK, (await RelatedIdsAsync(_release)).Length);
        Assert.Equal([_release], await RelatedIdsAsync(_hero));
        Assert.Empty(await RelatedIdsAsync(cape));

        await CommentAsync(_mona, (cape, Mention(_release)));

        Assert.Empty(await RelatedIdsAsync(cape));
    }

    [Fact]
    public async Task Mentions_posted_at_once_never_take_a_task_past_the_cap()
    {
        await FillAsync(_release, RelatedTask.MAX_PER_TASK - 1);
        List<long> writers = [];
        for (int index = 0; index < 6; index++)
            writers.Add(await _mona.QuickAddAsync(_project, $"Writer {index}"));

        await Task.WhenAll(writers.Select(writer => CommentAsync(_mona, (writer, Mention(_release)))));

        Assert.Equal(RelatedTask.MAX_PER_TASK, (await RelatedIdsAsync(_release)).Length);
    }

    private static string Mention(long taskId) => $"[x](hasana:task/{taskId})";

    private async Task FillAsync(long taskId, int count)
    {
        for (int index = 0; index < count; index++)
            await Related().RelateAsync(new RelateTaskForm { TaskId = taskId, RelatedId = await _mona.QuickAddAsync(_project, $"Part {index}") }, Ct);
    }

    private IRelatedTaskService Related() => _workspace.Server.Api<IRelatedTaskService>(_mona.Browser);

    private Task CommentAsync(TestWorkspace.Member member, (long TaskId, string Body) comment) =>
        _workspace.Server.Api<ICommentService>(member.Browser).AddCommentAsync(new NewCommentForm { TaskId = comment.TaskId, Body = comment.Body }, Ct);

    private async Task UnrelateAsync(long taskId)
    {
        RelatedTaskView link = Assert.Single((await _mona.Tasks.GetTaskAsync(taskId, Ct)).RelatedTasks!.Items);
        await Related().UnrelateAsync(new UnrelateTaskForm { TaskId = taskId, LinkId = link.LinkId }, Ct);
    }

    private async Task<long[]> RelatedIdsAsync(long taskId) =>
        (await _workspace.Admin.Tasks.GetTaskAsync(taskId, Ct)).RelatedTasks!.Items.Select(item => item.Id!.Value).Order().ToArray();

    private Task<IReadOnlyList<ActivityView>> ActivityAsync(long taskId) =>
        _workspace.Server.Api<ITaskActivityService>(_workspace.Admin.Browser).GetActivityAsync(taskId, Ct);
}
