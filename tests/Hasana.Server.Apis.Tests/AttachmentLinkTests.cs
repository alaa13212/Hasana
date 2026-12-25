using System.Net;
using Hasana.Application.Attachments;
using Hasana.Application.Comments;
using Hasana.Application.Deletion;
using Hasana.Application.Refusals;
using Hasana.Domain.Agents;
using Hasana.Domain.Attachments;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

/// <summary>The links an agent gets to files, opened by someone who is signed in nowhere.</summary>
public sealed class AttachmentLinkTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _omar = null!;
    private long _project;
    private long _task;
    private McpClient _agent = null!;
    private HttpClient _anyone = null!;

    private AttachmentCalls Files => new(_workspace, _mona);

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres);
        long art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Lead));
        _omar = await _workspace.AddPersonAsync("Omar Salem");
        _project = await _mona.CreateProjectAsync("Spring release", (art, ItemVisibility.Private));
        _task = await _mona.QuickAddAsync(_project, "Sketch the hero");
        _agent = await OpenAsync(_mona);
        _anyone = _workspace.Server.CreateClient();
    }

    public async ValueTask DisposeAsync()
    {
        _anyone.Dispose();
        await _agent.DisposeAsync();
        await _workspace.DisposeAsync();
    }

    [Fact]
    public async Task A_link_gives_the_file_to_be_saved_without_signing_in_for_60_minutes_and_no_longer()
    {
        long file = await Files.UploadAsync(new AttachmentPlace { TaskId = _task }, "مشهد.svg");

        AttachmentLink link = await LinkAsync(file);

        Assert.Equal(("مشهد.svg", 3, _workspace.Server.Clock.GetUtcNow() + TimeSpan.FromMinutes(60)), (link.Name, link.Size, link.ExpiresAt));
        Assert.True(Uri.TryCreate(link.Url, UriKind.Absolute, out _));
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(59));
        using HttpResponseMessage given = await _anyone.GetAsync(link.Url, Ct);
        Assert.Equal([1, 2, 3], await given.Content.ReadAsByteArrayAsync(Ct));
        Assert.Equal(("attachment", "مشهد.svg"), (given.Content.Headers.ContentDisposition!.DispositionType, given.Content.Headers.ContentDisposition.FileNameStar));
        Assert.True(given.Headers.CacheControl!.NoStore);
        Assert.EndsWith("; sandbox", Assert.Single(given.Headers.GetValues("Content-Security-Policy")));
        Assert.Equal("nosniff", Assert.Single(given.Headers.GetValues("X-Content-Type-Options")));

        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(link.Url));
    }

    [Fact]
    public async Task A_link_that_was_changed_or_whose_file_was_deleted_or_blocked_gives_nothing()
    {
        long file = await Files.UploadAsync(new AttachmentPlace { TaskId = _task }, "hero.png");
        string link = (await LinkAsync(file)).Url;

        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(link[..^4] + "AAAA"));
        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(link[..(link.LastIndexOf('/') + 1)] + file));
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(link));

        await SetScanAsync(file, ScanState.Infected);
        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(link));
        await SetScanAsync(file, ScanState.Ready);
        await Files.Service.RemoveAsync(file, Ct);
        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(link));
    }

    [Fact]
    public async Task A_link_gives_nothing_while_the_comment_the_task_or_the_project_of_its_file_is_deleted()
    {
        ICommentService comments = _workspace.Server.Api<ICommentService>(_mona.Browser);
        IDeletionService deletion = _workspace.Server.Api<IDeletionService>(_mona.Browser);
        long onComment = await Files.UploadAsync(new AttachmentPlace { TaskId = _task, IsForComment = true }, "note.txt");
        await comments.AddCommentAsync(new NewCommentForm { TaskId = _task, Body = "Look", AttachmentIds = [onComment] }, Ct);
        long comment = Assert.Single(await comments.GetCommentsAsync(_task, Ct)).Id;
        string link = (await LinkAsync(onComment)).Url;
        string onTask = (await LinkAsync(await Files.UploadAsync(new AttachmentPlace { TaskId = _task }, "hero.png"))).Url;

        await comments.DeleteCommentAsync(comment, Ct);
        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.OK), (await StatusAsync(link), await StatusAsync(onTask)));
        await comments.RestoreCommentAsync(comment, Ct);
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(link));

        await deletion.DeleteTaskAsync(_task, Ct);
        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (await StatusAsync(link), await StatusAsync(onTask)));
        await _workspace.Server.Api<IDeletionService>(_workspace.Admin.Browser).RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Task, Id = _task }, Ct);
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (await StatusAsync(link), await StatusAsync(onTask)));

        await deletion.DeleteProjectAsync(_project, Ct);
        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (await StatusAsync(link), await StatusAsync(onTask)));
    }

    [Theory]
    [InlineData(ScanState.Scanning)]
    [InlineData(ScanState.Infected)]
    public async Task A_file_being_scanned_or_blocked_gets_no_link(ScanState scan)
    {
        long file = await Files.UploadAsync(new AttachmentPlace { TaskId = _task }, "hero.png");
        await SetScanAsync(file, scan);

        await _agent.AssertRefusedAsync(Refusal.AttachmentBlocked, ("get_attachment_link", McpClientCalls.Args(new { attachmentId = file })));
    }

    [Fact]
    public async Task Only_a_file_on_a_task_the_person_may_read_gets_a_link_those_of_comments_too()
    {
        long onTask = await Files.UploadAsync(new AttachmentPlace { TaskId = _task }, "hero.png");
        long onProject = await Files.UploadAsync(new AttachmentPlace { ProjectId = _project }, "brief.pdf");
        long onComment = await Files.UploadAsync(new AttachmentPlace { TaskId = _task, IsForComment = true }, "note.txt");
        await RefuseAsync(_agent, onComment);
        await _workspace.Server.Api<ICommentService>(_mona.Browser).AddCommentAsync(new NewCommentForm { TaskId = _task, Body = "Look", AttachmentIds = [onComment] }, Ct);

        await using McpClient reader = await OpenAsync(_mona, AgentAccess.ReadOnly);
        await using McpClient stranger = await OpenAsync(_omar);
        foreach (long file in new[] { onTask, onComment })
        {
            AttachmentLink link = await reader.ReadAsync<AttachmentLink>("get_attachment_link", new { attachmentId = file });
            Assert.Equal(HttpStatusCode.OK, await StatusAsync(link.Url));
            await RefuseAsync(stranger, file);
        }

        await RefuseAsync(_agent, onProject);
        await RefuseAsync(_agent, long.MaxValue);
    }

    private Task<AttachmentLink> LinkAsync(long file) => _agent.ReadAsync<AttachmentLink>("get_attachment_link", new { attachmentId = file });

    private static Task RefuseAsync(McpClient agent, long file) => agent.AssertRefusedAsync(Refusal.UnknownAttachment, ("get_attachment_link", McpClientCalls.Args(new { attachmentId = file })));

    private async Task<HttpStatusCode> StatusAsync(string link)
    {
        using HttpResponseMessage answer = await _anyone.GetAsync(link, Ct);
        return answer.StatusCode;
    }

    private async Task SetScanAsync(long file, ScanState scan)
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await db.Attachments.Where(attachment => attachment.Id == file).ExecuteUpdateAsync(set => set.SetProperty(attachment => attachment.Scan, scan), Ct);
    }

    private async Task<McpClient> OpenAsync(TestWorkspace.Member person, AgentAccess access = AgentAccess.ReadAndChange) =>
        await _workspace.Server.Agents.OpenMcpAsync((await _workspace.Server.Agents.ConnectAsync(person.Browser, access)).AccessToken);
}
