using Hasana.Infrastructure.Database;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.EntityFrameworkCore;
using Hasana.Application.Comments;
using Hasana.Application.Intake;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Tasks;
using Hasana.Application.Activity;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

public sealed class MentionRelateTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ArtAndEngineeringCast _cast = null!;
    private long _release;
    private long _hero;

    /// <summary>Mona works on Art's projects, Lina leads Engineering, Omar is in no team.</summary>
    public async ValueTask InitializeAsync()
    {
        _cast = await ArtAndEngineeringCast.StartAsync(await TestWorkspace.StartAsync(postgres), new ArtAndEngineeringCast.Seats(Omar: null));
        _release = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Ship the spring release");
        _hero = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Sketch the hero");
    }

    public async ValueTask DisposeAsync() => await _cast.DisposeAsync();

    [Fact]
    public async Task Newly_mentioning_a_task_in_a_description_relates_it_once()
    {
        await _cast.Mona.DescribeAsync(_release, $"Needs {Mention(_hero)} and {Mention(_hero)}");

        Assert.Equal([_hero], await RelatedIdsAsync(_release));
        Assert.Equal([_release], await RelatedIdsAsync(_hero));
        Assert.Contains(await ActivityAsync(_hero), entry => entry is { Kind: ActivityKind.RelatedTaskAdded, To: "Ship the spring release" });

        await _cast.Mona.DescribeAsync(_release, "Nothing left");

        Assert.Equal([_hero], await RelatedIdsAsync(_release));
    }

    [Fact]
    public async Task A_link_taken_off_returns_only_when_the_task_is_mentioned_anew()
    {
        await _cast.Mona.DescribeAsync(_release, $"Needs {Mention(_hero)}");
        await UnrelateAsync(_release);

        await _cast.Mona.DescribeAsync(_release, $"Still needs {Mention(_hero)}");

        Assert.Empty(await RelatedIdsAsync(_release));
        Assert.Contains($"hasana:task/{_hero}", (await _cast.Mona.Tasks.GetTaskAsync(_release, Ct)).Description);

        await _cast.Mona.DescribeAsync(_release, "Needs nothing");
        await using (HasanaDbContext db = _cast.Workspace.OpenDatabase())
            await db.PendingMentions.Where(mention => mention.ItemId == _release).ExecuteDeleteAsync(Ct);

        await _cast.Mona.DescribeAsync(_release, $"Needs {Mention(_hero)} after all");

        Assert.Equal([_hero], await RelatedIdsAsync(_release));

        await UnrelateAsync(_release);
        await CommentAsync(_cast.Mona, (_release, $"Again {Mention(_hero)}"));

        Assert.Equal([_hero], await RelatedIdsAsync(_release));
    }

    [Fact]
    public async Task Posting_a_comment_that_mentions_a_task_relates_it_when_the_writer_may_change_either_task()
    {
        long engineeringProject = await _cast.Lina.CreateProjectAsync("Platform", _cast.EngineeringId);
        long platform = await _cast.Lina.QuickAddAsync(engineeringProject, "Upgrade the renderer");

        await CommentAsync(_cast.Omar, (_release, $"See {Mention(_hero)}"));

        Assert.Empty(await RelatedIdsAsync(_release));

        await CommentAsync(_cast.Lina, (_release, $"Waits for {Mention(platform)}"));

        Assert.Equal([platform], await RelatedIdsAsync(_release));
    }

    [Fact]
    public async Task A_comment_relates_only_the_mentioned_tasks_held_by_its_writer_when_they_may_not_change_the_task()
    {
        long cape = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Rig the cape");
        await _cast.Mona.AssignTeamAsync(_hero, _cast.EngineeringId);

        await CommentAsync(_cast.Lina, (_release, $"See {Mention(_hero)} {Mention(cape)}"));

        Assert.Equal([_hero], await RelatedIdsAsync(_release));
    }

    [Fact]
    public async Task Asking_the_requester_about_a_mentioned_task_relates_it()
    {
        await _cast.Mona.AssignTeamAsync(_hero, _cast.EngineeringId);

        await _cast.Workspace.Server.Api<IIntakeService>(_cast.Lina.Browser).AskRequesterAsync(new AskRequesterForm { TaskId = _hero, Question = $"Before {Mention(_release)}?" }, Ct);

        Assert.Equal([_release], await RelatedIdsAsync(_hero));
    }

    [Fact]
    public async Task A_mention_that_may_not_be_linked_stays_plain_and_the_text_is_saved()
    {
        long child = await _cast.Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = _hero, Name = "Pick colours" }, Ct);
        long grandchild = await _cast.Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = child, Name = "Check contrast" }, Ct);
        long secretProject = await _cast.Lina.CreateProjectAsync("Reorganisation", (_cast.EngineeringId, ItemVisibility.Private));
        long secret = await _cast.Lina.QuickAddAsync(secretProject, "Merge teams");

        await _cast.Mona.DescribeAsync(child, $"{Mention(child)} {Mention(_hero)} {Mention(grandchild)} {Mention(secret)} {Mention(0)}");
        await CommentAsync(_cast.Mona, (_hero, $"{Mention(grandchild)} {Mention(secret)}"));

        Assert.Empty(await RelatedIdsAsync(child));
        Assert.Empty(await RelatedIdsAsync(_hero));
        Assert.Contains($"hasana:task/{secret}", (await _cast.Mona.Tasks.GetTaskAsync(child, Ct)).Description);
    }

    [Fact]
    public async Task Mentions_past_the_cap_stay_plain()
    {
        await FillAsync(_release, RelatedTask.MAX_PER_TASK - 1);
        long cape = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Rig the cape");

        await _cast.Mona.DescribeAsync(_release, $"{Mention(_hero)} {Mention(cape)}");

        Assert.Equal(RelatedTask.MAX_PER_TASK, (await RelatedIdsAsync(_release)).Length);
        Assert.Equal([_release], await RelatedIdsAsync(_hero));
        Assert.Empty(await RelatedIdsAsync(cape));

        await CommentAsync(_cast.Mona, (cape, Mention(_release)));

        Assert.Empty(await RelatedIdsAsync(cape));
    }

    [Fact]
    public async Task Mentions_posted_at_once_never_take_a_task_past_the_cap()
    {
        await FillAsync(_release, RelatedTask.MAX_PER_TASK - 1);
        List<long> writers = [];
        for (int index = 0; index < 6; index++)
            writers.Add(await _cast.Mona.QuickAddAsync(_cast.ProjectId, $"Writer {index}"));

        await Task.WhenAll(writers.Select(writer => CommentAsync(_cast.Mona, (writer, Mention(_release)))));

        Assert.Equal(RelatedTask.MAX_PER_TASK, (await RelatedIdsAsync(_release)).Length);
    }

    private static string Mention(long taskId) => $"[x](hasana:task/{taskId})";

    private async Task FillAsync(long taskId, int count)
    {
        for (int index = 0; index < count; index++)
            await Related().RelateAsync(new RelateTaskForm { TaskId = taskId, RelatedId = await _cast.Mona.QuickAddAsync(_cast.ProjectId, $"Part {index}") }, Ct);
    }

    private IRelatedTaskService Related() => _cast.Workspace.Server.Api<IRelatedTaskService>(_cast.Mona.Browser);

    private Task CommentAsync(TestWorkspace.Member member, (long TaskId, string Body) comment) =>
        _cast.Workspace.Server.Api<ICommentService>(member.Browser).AddCommentAsync(new NewCommentForm { TaskId = comment.TaskId, Body = comment.Body }, Ct);

    private async Task UnrelateAsync(long taskId)
    {
        RelatedTaskView link = Assert.Single((await _cast.Mona.Tasks.GetTaskAsync(taskId, Ct)).RelatedTasks!.Items);
        await Related().UnrelateAsync(new UnrelateTaskForm { TaskId = taskId, LinkId = link.LinkId }, Ct);
    }

    private async Task<long[]> RelatedIdsAsync(long taskId) =>
        (await _cast.Workspace.Admin.Tasks.GetTaskAsync(taskId, Ct)).RelatedTasks!.Items.Select(item => item.Id!.Value).Order().ToArray();

    private Task<IReadOnlyList<ActivityView>> ActivityAsync(long taskId) =>
        _cast.Workspace.Server.Api<ITaskActivityService>(_cast.Workspace.Admin.Browser).GetActivityAsync(taskId, Ct);
}
