using Hasana.Application.Deletion;
using Hasana.Application.Goals;
using Hasana.Application.Projects;
using Hasana.Application.Tasks;
using Hasana.Domain.Goals;
using Hasana.Domain.Inbox;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

/// <summary>The Mentions of a description that saves itself: settled once its writer leaves the text, or some minutes after its last save.</summary>
public sealed class DescriptionLeavingTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _huda = null!;
    private TestWorkspace.Member _omar = null!;
    private long _art;
    private long _project;
    private long _task;
    private long _other;

    private string Omar => $"[@x](hasana:person/{_omar.Id})";

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres, IsolatedServer.WebAndWorkers);
        _art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Lead));
        _huda = await _workspace.AddPersonToAsync("Huda Nasser", (_art, TeamRole.Member));
        _omar = await _workspace.AddPersonAsync("Omar Haddad");
        _project = await _mona.CreateProjectAsync("Spring release", _art);
        _task = await _mona.QuickAddAsync(_project, "Sketch the hero");
        _other = await _mona.QuickAddAsync(_project, "Ink the hero");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_save_does_nothing_about_a_Mention_until_the_writer_leaves_the_text()
    {
        await SaveAsync(_mona, $"Ask {Omar} about [x](hasana:task/{_other})");

        Assert.Equal((0, 0, 0), await SettledAsync());

        await _huda.Tasks.LeaveTaskDescriptionAsync(_task, Ct);
        Assert.Equal((0, 0, 0), await SettledAsync());

        await _mona.Tasks.LeaveTaskDescriptionAsync(_task, Ct);
        Assert.Equal((1, 1, 1), await SettledAsync());
    }

    [Fact]
    public async Task A_Mention_taken_out_before_the_writer_leaves_does_nothing()
    {
        await SaveAsync(_mona, $"Ask {Omar} about [x](hasana:task/{_other})");
        await SaveAsync(_mona, "Ask");

        await _mona.Tasks.LeaveTaskDescriptionAsync(_task, Ct);

        Assert.Equal((0, 0, 0), await SettledAsync());
    }

    [Fact]
    public async Task Nobody_is_told_twice_by_leaving_again_by_a_Mention_put_back_or_by_someone_else_who_writes()
    {
        await SaveAsync(_mona, $"Ask {Omar}");
        await SaveAsync(_huda, $"Please ask {Omar}");
        await _huda.Tasks.LeaveTaskDescriptionAsync(_task, Ct);
        await _mona.Tasks.LeaveTaskDescriptionAsync(_task, Ct);
        await _mona.Tasks.LeaveTaskDescriptionAsync(_task, Ct);
        await SaveAsync(_mona, "Ask");
        await SaveAsync(_mona, $"Ask {Omar} again");
        await _mona.Tasks.LeaveTaskDescriptionAsync(_task, Ct);

        Assert.Equal(1, await _workspace.ToldAsync(_omar, NoticeKind.MentionedYou));
    }

    [Fact]
    public async Task A_Mention_the_description_had_before_and_that_is_put_back_while_writing_tells_nobody()
    {
        await _mona.DescribeAsync(_task, $"Ask {Omar}");
        await PassAsync(TimeSpan.FromMinutes(6));
        await SaveAsync(_huda, "Ask");
        await SaveAsync(_huda, $"Ask {Omar}");
        await _huda.Tasks.LeaveTaskDescriptionAsync(_task, Ct);

        Assert.Equal(1, await _workspace.ToldAsync(_omar, NoticeKind.MentionedYou));
    }

    [Fact]
    public async Task An_Agents_save_settles_what_it_added_and_leaves_what_its_person_is_still_writing()
    {
        await SaveAsync(_mona, $"Ask {Omar}");
        await using McpClient agent = await _workspace.Server.Agents.OpenMcpAsync((await _workspace.Server.Agents.ConnectAsync(_mona.Browser)).AccessToken);

        await agent.CallOkAsync("update_task", new { update = new { taskId = _task, description = $"Ask {Omar} and [@x](hasana:person/{_huda.Id}) about [x](hasana:task/{_other})" } });

        Assert.Equal((0, 0, 1), await SettledAsync());
        Assert.Equal(1, await _workspace.ToldAsync(_huda, NoticeKind.MentionedYou));

        await _mona.Tasks.LeaveTaskDescriptionAsync(_task, Ct);
        Assert.Equal((1, 1, 1), await SettledAsync());
        Assert.Equal(1, await _workspace.ToldAsync(_huda, NoticeKind.MentionedYou));
    }

    [Fact]
    public async Task Minutes_after_the_last_save_the_Mentions_of_a_writer_who_never_left_are_settled()
    {
        await SaveAsync(_mona, $"Ask {Omar} about [x](hasana:task/{_other})");
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(4));
        await SaveAsync(_mona, $"Ask {Omar} about [x](hasana:task/{_other}) soon");
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(4));
        await Task.Delay(TimeSpan.FromSeconds(1), TimeProvider.System, Ct);
        Assert.Equal((0, 0, 0), await SettledAsync());

        await PassAsync(TimeSpan.FromMinutes(2));

        Assert.Equal((1, 1, 1), await SettledAsync());
    }

    [Fact]
    public async Task A_deleted_tasks_Mentions_are_forgotten()
    {
        await SaveAsync(_mona, $"Ask {Omar}");
        await _workspace.Server.Api<IDeletionService>(_mona.Browser).DeleteTaskAsync(_task, Ct);

        await PassAsync(TimeSpan.FromMinutes(6));

        Assert.Equal(0, await _workspace.ToldAsync(_omar, NoticeKind.MentionedYou));
    }

    [Fact]
    public async Task A_Project_description_tells_whoever_it_mentions_once_its_writer_leaves()
    {
        IProjectOverviewService overviews = _workspace.Server.Api<IProjectOverviewService>(_mona.Browser);
        await overviews.DescribeProjectAsync(new ProjectDescriptionForm { ProjectId = _project, Description = $"For {Omar}" }, Ct);
        Assert.Equal(0, await _workspace.ToldAsync(_omar, NoticeKind.MentionedInProject));

        await overviews.LeaveProjectDescriptionAsync(_project, Ct);
        await PassAsync(TimeSpan.FromMinutes(6));

        Assert.Equal(1, await _workspace.ToldAsync(_omar, NoticeKind.MentionedInProject));
    }

    [Fact]
    public async Task A_goals_description_tells_whoever_it_mentions_once_its_writer_leaves_or_minutes_later()
    {
        IGoalService goals = _workspace.Server.Api<IGoalService>(_mona.Browser);
        long goal = await goals.CreateGoalAsync(new NewGoalForm { Name = "Double installs", TeamId = _art, Period = GoalPeriod.Between(new DateOnly(2026, 1, 1), new DateOnly(2026, 3, 31)) }, Ct);
        await goals.DescribeAsync(new GoalDescriptionForm { GoalId = goal, Description = $"For {Omar}" }, Ct);
        await goals.LeaveDescriptionAsync(goal, Ct);
        Assert.Equal(1, await _workspace.ToldAsync(_omar, NoticeKind.MentionedInGoal));

        await goals.DescribeAsync(new GoalDescriptionForm { GoalId = goal, Description = $"For {Omar} and [@x](hasana:person/{_huda.Id})" }, Ct);
        await PassAsync(TimeSpan.FromMinutes(6));

        Assert.Equal((1, 1), (await _workspace.ToldAsync(_omar, NoticeKind.MentionedInGoal), await _workspace.ToldAsync(_huda, NoticeKind.MentionedInGoal)));
    }

    private Task SaveAsync(TestWorkspace.Member writer, string description) => writer.Tasks.DescribeTaskAsync(new TaskDescriptionForm { TaskId = _task, Description = description }, Ct);

    /// <summary>How often Omar was told of the task, how many follow it and how many tasks are related to it.</summary>
    private async Task<(int Told, int Followers, int Related)> SettledAsync()
    {
        TaskDetail task = await _mona.Tasks.GetTaskAsync(_task, Ct);
        return (await _workspace.ToldAsync(_omar, NoticeKind.MentionedYou), task.Followers.Count(follower => follower.Id == _omar.Id), task.RelatedTasks?.Items.Count ?? 0);
    }

    /// <summary>Lets <paramref name="time" /> pass and the jobs due by then run, until nobody is writing.</summary>
    private async Task PassAsync(TimeSpan time)
    {
        _workspace.Server.Clock.Advance(time);
        for (int attempt = 0; attempt < 400 && await IsWritingAsync(); attempt++)
        {
            _workspace.Server.Clock.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(TimeSpan.FromMilliseconds(25), TimeProvider.System, Ct);
        }

        Assert.False(await IsWritingAsync());
    }

    private async Task<bool> IsWritingAsync()
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        return await db.PendingMentions.AnyAsync(Ct);
    }
}
