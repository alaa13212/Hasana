using Hasana.Application.Comments;
using Hasana.Application.Drafts;
using Hasana.Application.Deletion;
using Hasana.Application.Refusals;
using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Domain.Comments;
using Hasana.Domain.Drafts;
using Hasana.Domain.Tasks;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

public sealed class MentionFollowTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _omar = null!;
    private ICommentService _monaComments = null!;
    private long _art;
    private long _parent;
    private long _task;
    private long _child;
    private long _sibling;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _omar = await _workspace.AddPersonAsync("Omar Haddad");
        _monaComments = _workspace.Server.Api<ICommentService>(_mona.Browser);
        long project = await _mona.CreateProjectAsync("Reorg", (_art, ProjectVisibility.Private));
        _parent = await _mona.QuickAddAsync(project, "Plan the launch");
        _task = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = _parent, Name = "Sketch the hero" }, Ct);
        _child = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = _task, Name = "Ink the hero" }, Ct);
        _sibling = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = _parent, Name = "Print the posters" }, Ct);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_description_that_mentions_a_person_makes_them_follow_and_read_the_task_its_parents_and_its_subtasks_only()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _omar.Tasks.GetTaskAsync(_task, Ct));

        await _mona.DescribeAsync(_task, $"Ask [@x](hasana:person/{_omar.Id})");

        Assert.Equal([_omar.Id], await FollowerIdsAsync(_task));
        foreach (long readable in new[] { _task, _parent, _child })
            Assert.Equal(readable, (await _omar.Tasks.GetTaskAsync(readable, Ct)).Id);

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _omar.Tasks.GetTaskAsync(_sibling, Ct));
    }

    [Fact]
    public async Task A_comment_that_mentions_a_person_makes_them_follow_the_task()
    {
        await CommentAsync($"[@x](hasana:person/{_omar.Id}) please look");

        Assert.Equal([_omar.Id], await FollowerIdsAsync(_task));
        Assert.Equal(_task, (await _omar.Tasks.GetTaskAsync(_task, Ct)).Id);
    }

    [Fact]
    public async Task A_guest_follows_when_mentioned_and_a_follower_of_a_subtask_does_not_read_its_other_subtasks_or_the_project()
    {
        TestWorkspace.Member guest = await _workspace.AddPersonToAsync("Huda Karim", (_art, TeamRole.Guest));

        await CommentAsync($"[@x](hasana:person/{guest.Id})");

        Assert.Equal([guest.Id], await FollowerIdsAsync(_task));
        Assert.Equal(_parent, (await guest.Tasks.GetTaskAsync(_parent, Ct)).Id);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => guest.Tasks.GetTaskAsync(_sibling, Ct));
    }

    [Fact]
    public async Task Only_a_mention_new_to_the_save_follows_so_someone_who_stopped_following_stays_out_of_an_edit_that_keeps_their_mention()
    {
        string mention = $"[@x](hasana:person/{_omar.Id})";
        await _mona.DescribeAsync(_task, $"Ask {mention}");
        await _omar.Followers.UnfollowTaskAsync(_task, Ct);

        await _mona.DescribeAsync(_task, $"Please ask {mention} soon");

        Assert.Empty(await FollowerIdsAsync(_task));

        await CommentAsync($"Again {mention}");

        Assert.Equal([_omar.Id], await FollowerIdsAsync(_task));
    }

    [Fact]
    public async Task Removing_a_mention_or_deleting_the_comment_that_holds_it_does_not_unfollow()
    {
        await _mona.DescribeAsync(_task, $"Ask [@x](hasana:person/{_omar.Id})");
        long comment = await CommentAsync($"[@x](hasana:person/{_omar.Id})");

        await _mona.DescribeAsync(_task, "No one to ask");
        await _monaComments.DeleteCommentAsync(comment, Ct);

        Assert.Equal([_omar.Id], await FollowerIdsAsync(_task));
    }

    [Fact]
    public async Task A_mention_in_a_draft_follows_nobody_until_it_is_saved()
    {
        await _workspace.Server.Api<IDraftService>(_mona.Browser)
            .SaveDraftAsync(new SaveDraftForm { TaskId = _task, Kind = DraftKind.Description, Text = $"Ask [@x](hasana:person/{_omar.Id})" }, Ct);

        Assert.Empty(await FollowerIdsAsync(_task));
    }

    [Fact]
    public async Task A_deactivated_person_and_a_team_make_nobody_follow()
    {
        TestWorkspace.Member gone = await _workspace.AddPersonAsync("Sara Nasser");
        await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        await using (HasanaDbContext db = _workspace.OpenDatabase())
            await db.People.Where(person => person.Id == gone.Id).ExecuteUpdateAsync(setters => setters.SetProperty(person => person.DeactivatedAt, HasanaServer.START), Ct);

        await CommentAsync($"[@x](hasana:person/{gone.Id}) [Art](hasana:team/{_art})");

        Assert.Empty(await FollowerIdsAsync(_task));
    }

    [Fact]
    public async Task A_follower_of_a_subtask_finds_the_parent_in_search_but_not_its_other_subtasks()
    {
        await CommentAsync($"[@x](hasana:person/{_omar.Id})");

        ISearchService search = _workspace.Server.Api<ISearchService>(_omar.Browser);

        Assert.Equal([_parent], (await search.SearchAsync(new SearchForm { Text = "launch", Kind = SearchKind.Task }, Ct)).Tasks.Items.Select(task => task.Id));
        Assert.Empty((await search.SearchAsync(new SearchForm { Text = "posters", Kind = SearchKind.Task }, Ct)).Tasks.Items);
    }

    [Fact]
    public async Task A_follower_of_a_deleted_subtask_does_not_read_its_parents_until_it_is_restored()
    {
        await CommentAsync($"[@x](hasana:person/{_omar.Id})");
        Assert.Equal(_parent, (await _omar.Tasks.GetTaskAsync(_parent, Ct)).Id);

        await _workspace.Server.Api<IDeletionService>(_mona.Browser).DeleteTaskAsync(_task, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _omar.Tasks.GetTaskAsync(_parent, Ct));
        Assert.Empty((await _workspace.Server.Api<ISearchService>(_omar.Browser).SearchAsync(new SearchForm { Text = "launch", Kind = SearchKind.Task }, Ct)).Tasks.Items);
    }

    [Fact]
    public async Task A_person_who_follows_in_the_same_change_is_not_added_again()
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await using AsyncServiceScope scope = _workspace.Server.Services.CreateAsyncScope();
        IMentionFollowing following = scope.ServiceProvider.GetRequiredService<IMentionFollowing>();
        db.TaskFollowers.Add(new TaskFollower { TaskId = _task, PersonId = _omar.Id });

        await following.FollowMentionedPeopleAsync(_task, [new MentionLink(MentionKind.Person, _omar.Id)], Ct);
        await db.SaveChangesAsync(Ct);

        Assert.Equal([_omar.Id], await FollowerIdsAsync(_task));
    }

    [Fact]
    public async Task Two_mentions_and_the_persons_own_follow_at_the_same_time_leave_one_follower_and_fail_nobody()
    {
        TestWorkspace.Member lina = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Member));
        string mention = $"[@x](hasana:person/{lina.Id})";
        ICommentService other = _workspace.Server.Api<ICommentService>(_mona.Browser);
        for (int race = 0; race < 5; race++)
        {
            long task = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = _parent, Name = $"Race {race}" }, Ct);

            await Task.WhenAll(
                _monaComments.AddCommentAsync(new NewCommentForm { TaskId = task, Body = mention }, Ct),
                other.AddCommentAsync(new NewCommentForm { TaskId = task, Body = mention }, Ct),
                lina.Followers.FollowTaskAsync(task, Ct));

            Assert.Equal([lina.Id], await FollowerIdsAsync(task));
        }
    }

    private async Task<long> CommentAsync(string body) => await _monaComments.AddCommentAsync(new NewCommentForm { TaskId = _task, Body = body }, Ct);

    private async Task<List<long>> FollowerIdsAsync(long taskId)
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        return await db.TaskFollowers.Where(follower => follower.TaskId == taskId).Select(follower => follower.PersonId).ToListAsync(Ct);
    }
}
