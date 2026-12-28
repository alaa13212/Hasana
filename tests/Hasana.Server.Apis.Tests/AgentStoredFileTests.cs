using Hasana.Application.Comments;
using Hasana.Application.Refusals;
using Hasana.Domain.Comments;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

/// <summary>What stays in the storage of the files an agent sends with a call that fails.</summary>
public sealed class AgentStoredFileTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Runs before someone new to the task is made its Follower.</summary>
    private readonly BeforeQuery _following = new("INSERT INTO task_followers");

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;

    /// <summary>Someone in no team.</summary>
    private TestWorkspace.Member _omar = null!;

    private long _project;
    private long _task;
    private McpClient _agent = null!;

    private InMemoryAttachmentStorage Files => _workspace.Server.Files;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAloneAsync(postgres, ServerKind.WebAndWorkers);
        _workspace.Server.Intercept(_following);
        long art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Lead));
        _agent = await OpenAsync(_mona);
        _omar = await _workspace.AddPersonAsync("Omar Salem");
        _project = await _mona.CreateProjectAsync("Spring release", (art, ItemVisibility.Private));
        _task = await _mona.QuickAddAsync(_project, "Sketch the hero");
    }

    public async ValueTask DisposeAsync()
    {
        await _agent.DisposeAsync();
        await _workspace.DisposeAsync();
    }

    [Theory]
    [InlineData("create_task")]
    [InlineData("add_comment")]
    [InlineData("add_attachments")]
    public async Task A_call_whose_later_file_fails_leaves_no_file(string tool)
    {
        Files.SavesLeft = 1;

        await FailAsync(tool);

        Assert.Equal(-1, Files.SavesLeft);
        await AssertNothingAddedAsync();
        Assert.Empty(Files.Keys);
    }

    [Theory]
    [InlineData("create_task", "tasks")]
    [InlineData("add_comment", "comments")]
    [InlineData("add_attachments", "attachments")]
    public async Task A_call_whose_commit_fails_leaves_no_file(string tool, string table)
    {
        FailingCommits commits = new($"INSERT INTO {table}");
        _workspace.Server.Intercept(commits);

        await FailAsync(tool);

        Assert.Equal(1, commits.Count);
        await AssertNothingAddedAsync();
        Assert.Empty(Files.Keys);
    }

    [Theory]
    [InlineData("create_task", "tasks")]
    [InlineData("add_comment", "comments")]
    [InlineData("add_attachments", "attachments")]
    public async Task A_call_whose_commit_is_made_though_its_answer_is_lost_keeps_its_files(string tool, string table)
    {
        FailingCommits commits = new($"INSERT INTO {table}") { IsMade = true };
        _workspace.Server.Intercept(commits);

        await FailAsync(tool);

        Assert.Equal(1, commits.Count);
        Assert.Equal(2, Files.Keys.Count);
    }

    [Theory]
    [InlineData("create_task", "tasks")]
    [InlineData("add_comment", "comments")]
    [InlineData("add_attachments", "attachments")]
    public async Task Files_a_failed_call_could_not_delete_are_deleted_a_day_later(string tool, string table)
    {
        FailingCommits commits = new($"INSERT INTO {table}");
        _workspace.Server.Intercept(commits);
        Files.FailingDeletes = 2;

        await FailAsync(tool);

        Assert.Equal(1, commits.Count);
        Assert.Equal(2, Files.Keys.Count);
        _workspace.Server.Clock.Advance(TimeSpan.FromDays(1));
        await _workspace.RunJobsUntilFilesKeptAsync(0);
    }

    [Fact]
    public async Task A_failed_call_ends_and_its_files_are_deleted_later_when_storage_never_answers_a_delete()
    {
        _workspace.Server.Intercept(new FailingCommits("INSERT INTO comments"));
        Files.SilentDeletes = 1;

        Task failing = FailAsync("add_comment");
        while (!failing.IsCompleted)
        {
            _workspace.Server.Clock.Advance(TimeSpan.FromSeconds(5));
            await Task.Delay(TimeSpan.FromMilliseconds(25), TimeProvider.System, Ct);
        }

        await failing;
        Assert.Equal((0, 2), (Files.SilentDeletes, Files.Keys.Count));
        Files.SilentDeletes = 1;
        _workspace.Server.Clock.Advance(TimeSpan.FromDays(1));
        await _workspace.RunJobsUntilFilesKeptAsync(0);
        Assert.Equal(0, Files.SilentDeletes);
    }

    [Fact]
    public async Task A_call_refused_for_its_words_its_links_or_its_task_stores_nothing()
    {
        object[] files = [FileOf("a.txt")];
        object[] script = [new { url = "javascript:alert(1)" }];
        await using McpClient outsider = await OpenAsync(_omar);

        await _agent.AssertRefusedAsync(Refusal.InvalidLink, ("add_comment", McpClientCalls.Args(new { comment = new { taskId = _task, body = "See", files, links = script } })));
        await _agent.AssertRefusedAsync(Refusal.CommentTooLong, ("add_comment", McpClientCalls.Args(new { comment = new { taskId = _task, body = new string('a', Comment.MAX_TYPED_BODY_LENGTH + 1), files } })));
        await _agent.AssertRefusedAsync(Refusal.InvalidLink, ("add_attachments", McpClientCalls.Args(new { attachments = new { taskId = _task, files, links = script } })));
        await _agent.AssertRefusedAsync(Refusal.InvalidLink, ("create_task", McpClientCalls.Args(new { task = new { projectId = _project, name = "Ink", files, links = script } })));
        await outsider.AssertRefusedAsync(Refusal.UnknownProject, ("create_task", McpClientCalls.Args(new { task = new { projectId = _project, name = "Ink", files } })));
        await outsider.AssertRefusedAsync(Refusal.UnknownTask, ("add_comment", McpClientCalls.Args(new { comment = new { taskId = _task, body = "See", files } })));
        await outsider.AssertRefusedAsync(Refusal.UnknownTask, ("add_attachments", McpClientCalls.Args(new { attachments = new { taskId = _task, files } })));

        Assert.Empty(Files.Keys);
        await using HasanaDbContext db = _workspace.OpenDatabase();
        Assert.False(await db.Jobs.AnyAsync(job => job.Type.Contains("ReleaseAttachmentContent"), Ct));
    }

    [Fact]
    public async Task A_comment_that_loses_a_race_is_added_again_with_the_files_stored_once_and_kept()
    {
        int follows = 0;
        _following.Run(async () =>
        {
            follows++;
            await _workspace.FollowDirectlyAsync(_task, _omar);
        });
        Files.SavesLeft = 2;

        await _agent.CallOkAsync("add_comment", new { comment = new { taskId = _task, body = $"Over to [Omar](hasana:person/{_omar.Id}).", files = new[] { FileOf("a.txt"), FileOf("b.txt") } } });

        Assert.Equal(1, follows);
        CommentView comment = Assert.Single(await _workspace.Server.Api<ICommentService>(_mona.Browser).GetCommentsAsync(_task, Ct));
        Assert.Equal(["a.txt", "b.txt"], comment.Attachments!.Select(attachment => attachment.Name));
        Assert.Equal(2, Files.Keys.Count);
    }

    private static object FileOf(string name) => new { name, contentBase64 = Convert.ToBase64String("clean"u8) };

    private async Task<McpClient> OpenAsync(TestWorkspace.Member person) =>
        await _workspace.Server.Agents.OpenMcpAsync((await _workspace.Server.Agents.ConnectAsync(person.Browser)).AccessToken);

    /// <summary>Calls <paramref name="tool" /> with two files and fails unless the call does.</summary>
    private async Task FailAsync(string tool)
    {
        object[] files = [FileOf("a.txt"), FileOf("b.txt")];
        object arguments = tool switch
        {
            "create_task" => new { task = new { projectId = _project, name = "Ink the hero", files } },
            "add_comment" => new { comment = new { taskId = _task, body = "See", files } },
            _ => new { attachments = new { taskId = _task, files } },
        };
        Assert.True((await _agent.CallToolAsync(tool, McpClientCalls.Args(arguments), cancellationToken: Ct)).IsError);
    }

    /// <summary>Fails if a second task, a comment or an attachment is there.</summary>
    private async Task AssertNothingAddedAsync()
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        Assert.Equal((1, 0, 0), (await db.Tasks.CountAsync(Ct), await db.Comments.CountAsync(Ct), await db.Attachments.CountAsync(Ct)));
    }
}
