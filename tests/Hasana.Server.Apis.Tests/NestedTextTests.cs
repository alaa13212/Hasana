using Hasana.Application.Agents;
using Hasana.Application.Attachments;
using Hasana.Application.Comments;
using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Domain.Agents;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

/// <summary>Text nested deeper than can be shown formatted is saved and shown as typed.</summary>
public sealed class NestedTextTests(PostgresContainer postgres) : IAsyncLifetime
{
    /// <summary>Levels just over what Markdig renders.</summary>
    private const int LEVELS = 130;

    /// <summary>More open brackets than Markdig parses.</summary>
    private static readonly string BRACKETS = new('[', 10_300);

    private static readonly string NESTED = $"{new string('*', LEVELS * 2)}nautilus{new string('*', LEVELS * 2)}";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private ICommentService _comments = null!;
    private long _task;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres);
        long art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        _comments = _workspace.Server.Api<ICommentService>(_mona.Browser);
        _task = await _mona.QuickAddAsync(await _mona.CreateProjectAsync("Spring release", art), "Sketch the hero");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_comment_nested_too_deep_shows_as_typed_beside_the_others()
    {
        await CommentAsync("**Before**");
        await CommentAsync(NESTED);
        await CommentAsync(BRACKETS);
        await CommentAsync("**After**");

        IReadOnlyList<CommentView> comments = await _comments.GetCommentsAsync(_task, Ct);

        Assert.Equal(["<p dir=\"ltr\"><strong>Before</strong></p>\n", $"<p dir=\"ltr\">{NESTED}</p>\n", $"<p dir=\"ltr\">{BRACKETS}</p>\n", "<p dir=\"ltr\"><strong>After</strong></p>\n"],
            comments.Select(comment => comment.BodyHtml));
    }

    [Fact]
    public async Task A_comment_already_stored_with_deep_nesting_hides_none_of_the_others()
    {
        await CommentAsync("Before");
        long nested = await CommentAsync("Nested");
        await using (HasanaDbContext db = _workspace.OpenDatabase())
            await db.Comments.Where(comment => comment.Id == nested).ExecuteUpdateAsync(comment => comment.SetProperty(row => row.Body, NESTED), Ct);

        IReadOnlyList<CommentView> comments = await _comments.GetCommentsAsync(_task, Ct);

        Assert.Equal(["<p dir=\"ltr\">Before</p>\n", $"<p dir=\"ltr\">{NESTED}</p>\n"], comments.Select(comment => comment.BodyHtml));
    }

    [Fact]
    public async Task A_description_nested_too_deep_is_saved_shown_edited_found_and_read_by_an_agent()
    {
        await _mona.DescribeAsync(_task, NESTED);

        TaskDetail detail = await _mona.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal((NESTED, $"<p dir=\"ltr\">{NESTED}</p>\n"), (detail.Description, detail.DescriptionHtml));

        SearchResults found = await _workspace.Server.Api<ISearchService>(_mona.Browser).SearchAsync(new SearchForm { Text = "nautilus" }, Ct);
        Assert.Equal(_task, Assert.Single(found.Tasks.Items).Id);

        await using McpClient agent = await _workspace.Server.Agents.OpenMcpAsync((await _workspace.Server.Agents.ConnectAsync(_mona.Browser, AgentAccess.ReadOnly)).AccessToken);
        Assert.Equal(NESTED, (await agent.ReadAsync<AgentTask>("get_task", new { taskId = _task })).Description);

        await _mona.DescribeAsync(_task, "Flat");
        Assert.Equal("Flat", (await _mona.Tasks.GetTaskAsync(_task, Ct)).Description);
    }

    [Fact]
    public async Task A_Markdown_file_nested_too_deep_shows_only_its_source()
    {
        long file = await new AttachmentCalls(_workspace, _mona).UploadAsync(new AttachmentPlace { TaskId = _task }, ("nested.md", new StringContent(NESTED)));

        AttachmentText shown = await _workspace.Server.Api<IAttachmentTextService>(_mona.Browser).GetTextAsync(file, Ct);

        Assert.Equal((AttachmentTextState.Shown, null, NESTED), (shown.State, shown.RichTextHtml, shown.Source));
    }

    private Task<long> CommentAsync(string body) => _comments.AddCommentAsync(new NewCommentForm { TaskId = _task, Body = body }, Ct);
}
