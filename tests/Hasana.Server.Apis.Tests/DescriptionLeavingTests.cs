using Hasana.Application.Tasks;
using Hasana.Domain.Inbox;
using Hasana.Domain.Teams;
using Hasana.Server.Apis.Tests.Extensions;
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
        _workspace = await TestWorkspace.StartAloneAsync(postgres, ServerKind.WebAndWorkers);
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

    private Task SaveAsync(TestWorkspace.Member writer, string description) => writer.Tasks.DescribeTaskAsync(new TaskDescriptionForm { TaskId = _task, Description = description }, Ct);

    /// <summary>How often Omar was told of the task, how many follow it and how many tasks are related to it.</summary>
    private async Task<(int Told, int Followers, int Related)> SettledAsync()
    {
        TaskDetail task = await _mona.Tasks.GetTaskAsync(_task, Ct);
        return (await _workspace.ToldAsync(_omar, NoticeKind.MentionedYou), task.Followers.Count(follower => follower.Id == _omar.Id), task.RelatedTasks?.Items.Count ?? 0);
    }
}
