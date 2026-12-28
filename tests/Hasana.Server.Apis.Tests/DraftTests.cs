using System.Net;
using Hasana.Application.Attachments;
using Hasana.Application.Comments;
using Hasana.Application.Deletion;
using Hasana.Application.Drafts;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Domain.Comments;
using Hasana.Domain.Drafts;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Server.Client.LiveUpdates;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.Client;
using static Hasana.Server.Apis.Tests.AgentClientCalls;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

/// <summary>Drafts of comments: kept for their author alone until posted or thrown away.</summary>
public sealed class DraftTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _huda = null!;
    private long _art;
    private long _project;
    private long _task;

    private DraftPlace Here => DraftPlace.OfComment(_task);

    public async ValueTask InitializeAsync() => await SeatAsync(await TestWorkspace.StartAloneAsync(postgres));

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_draft_is_there_in_another_browser_and_changes_nothing_on_the_task()
    {
        long version = await SaveAsync(_mona, "Front and side");

        TestWorkspace.Member elsewhere = _mona with { Browser = _workspace.Server.CreateSessionBrowser(_mona.Id) };
        DraftView draft = (await ReadAsync(elsewhere))!;

        Assert.Equal((version, "Front and side", false), (draft.Version, draft.Text, draft.IsTaskClosedSince));
        Assert.Empty(await Comments(_mona).GetCommentsAsync(_task, Ct));
        Assert.Null(await ReadAsync(_huda));
        Assert.Empty(await ListAsync(_huda));
        await using HasanaDbContext db = _workspace.OpenDatabase();
        Assert.Empty(await db.InboxItems.ToListAsync(Ct));
    }

    [Fact]
    public async Task A_draft_is_never_found_by_search()
    {
        long file = await UploadAsync(_mona, "zeppelin.png");
        await SaveAsync(_mona, CommentWith("zeppelin", file));

        SearchResults results = await _workspace.Server.Api<ISearchService>(_mona.Browser).SearchAsync(new SearchForm { Text = "zeppelin" }, Ct);

        Assert.Equal(0, results.Tasks.Total);
    }

    [Fact]
    public async Task A_comment_draft_keeps_its_files_and_links_in_order()
    {
        long file = await UploadAsync(_mona, "hero.png");
        SaveDraftForm form = CommentWith(string.Empty, file);
        form.Links.Add(new NewLinkForm { Url = "https://example.com/brief", Name = " Brief " });

        await SaveAsync(_mona, form);

        DraftView draft = (await ReadAsync(_mona))!;
        Assert.Equal(new DraftFileView(file, "hero.png", 3), Assert.Single(draft.Files));
        Assert.Equal(new DraftLinkView("https://example.com/brief", "Brief"), Assert.Single(draft.Links));
        DraftSummary summary = Assert.Single(await ListAsync(_mona));
        Assert.Equal((_task, "Sketch the hero", string.Empty, 2),
            (summary.TaskId!.Value, summary.ItemName, summary.Excerpt, summary.AttachmentCount));
    }

    [Fact]
    public async Task A_draft_takes_a_hundred_files_and_links_together_and_one_that_has_more_can_be_edited_but_not_grow()
    {
        SaveDraftForm form = CommentWith("Look", await UploadAsync(_mona, "hero.png"));
        form.Links.AddRange(LinksTo(100));
        await TestWorkspace.AssertRefusedAsync(Refusal.TooManyCommentAttachments, () => SaveAsync(_mona, form));
        Assert.Null(await ReadAsync(_mona));

        form.Links.RemoveAt(0);
        form.BaseVersion = await SaveAsync(_mona, form);
        await using (HasanaDbContext db = _workspace.OpenDatabase())
        {
            Draft draft = await db.Drafts.SingleAsync(Ct);
            draft.Links.AddRange(LinksTo(5).Select(link => new DraftLink { Url = link.Url }));
            await db.SaveChangesAsync(Ct);
        }

        form.Links.AddRange(LinksTo(5));
        form.Text = "Look again";
        await SaveAsync(_mona, form);
        DraftView kept = (await ReadAsync(_mona))!;
        Assert.Equal(("Look again", 104), (kept.Text, kept.Links.Count));

        form.Links.AddRange(LinksTo(1));
        await TestWorkspace.AssertRefusedAsync(Refusal.TooManyCommentAttachments, () => SaveAsync(_mona, form));

        static IEnumerable<NewLinkForm> LinksTo(int count) => Enumerable.Range(1, count).Select(number => new NewLinkForm { Url = $"https://example.com/{number}" });
    }

    [Fact]
    public async Task A_draft_holds_only_its_authors_unposted_uploads_on_that_task()
    {
        long theirs = await UploadAsync(_huda, "theirs.png");
        long posted = await UploadAsync(_mona, "posted.png");
        await Comments(_mona).AddCommentAsync(new NewCommentForm { TaskId = _task, Body = "Here", AttachmentIds = [posted] }, Ct);

        SaveDraftForm form = CommentWith("Look", theirs);
        form.AttachmentIds.Add(posted);
        await SaveAsync(_mona, form);

        Assert.Empty((await ReadAsync(_mona))!.Files);
    }

    [Fact]
    public async Task The_home_excerpt_is_plain_words_that_keep_a_mentions_words()
    {
        await SaveAsync(_mona, $"## Rig\n\n- **hero** for [@Huda Nasser](hasana:person/{_huda.Id}) on [the board](https://example.com/b)");

        Assert.Equal("Rig hero for @Huda Nasser on the board", Assert.Single(await ListAsync(_mona)).Excerpt);
    }

    [Fact]
    public async Task The_home_list_is_newest_first()
    {
        long other = await _mona.QuickAddAsync(_project, "Sketch the logo");
        await SaveAsync(_mona, "  First  ");
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await SaveAsync(_mona, new SaveDraftForm { Place = DraftPlace.OfComment(other), Text = new string('x', 500) });

        IReadOnlyList<DraftSummary> list = await ListAsync(_mona);

        Assert.Equal([other, _task], list.Select(draft => draft.TaskId!.Value));
        Assert.Equal((160, "First"), (list[0].Excerpt.Length, list[1].Excerpt));
    }

    [Fact]
    public async Task Posting_the_comment_removes_its_draft_and_keeps_the_posted_file()
    {
        long file = await UploadAsync(_mona, "hero.png");
        long dropped = await UploadAsync(_mona, "old.png");
        SaveDraftForm form = CommentWith("Here", file);
        form.AttachmentIds.Add(dropped);
        await SaveAsync(_mona, form);

        await Comments(_mona).AddCommentAsync(new NewCommentForm { TaskId = _task, Body = "Here", AttachmentIds = [file] }, Ct);

        Assert.Equal(0, await DraftCountAsync());
        Assert.Equal(HttpStatusCode.OK, await DownloadStatusAsync(file));
        Assert.Equal(HttpStatusCode.NotFound, await DownloadStatusAsync(dropped));
    }

    [Fact]
    public async Task Discarding_a_draft_or_dropping_one_of_its_files_releases_the_file()
    {
        await UseAsync(await TestWorkspace.StartAloneAsync(postgres, ServerKind.WebAndWorkers));
        long kept = await UploadAsync(_mona, "kept.png");
        long dropped = await UploadAsync(_mona, "dropped.png");
        SaveDraftForm form = CommentWith("Here", kept);
        form.AttachmentIds.Add(dropped);
        form.BaseVersion = await SaveAsync(_mona, form);

        form.AttachmentIds = [kept];
        await SaveAsync(_mona, form);

        Assert.Equal(HttpStatusCode.NotFound, await DownloadStatusAsync(dropped));
        await _workspace.RunJobsUntilFilesKeptAsync(1);

        await Drafts(_mona).DiscardDraftAsync(Here, Ct);

        Assert.Equal(HttpStatusCode.NotFound, await DownloadStatusAsync(kept));
        await _workspace.RunJobsUntilFilesKeptAsync(0);
    }

    [Fact]
    public async Task A_drafts_files_outlast_the_day_an_abandoned_upload_is_given()
    {
        await UseAsync(await TestWorkspace.StartAloneAsync(postgres, ServerKind.WebAndWorkers));
        long held = await UploadAsync(_mona, "held.png");
        await UploadAsync(_mona, "abandoned.png");
        await SaveAsync(_mona, CommentWith("Here", held));

        _workspace.Server.Clock.Advance(TimeSpan.FromDays(7));

        await _workspace.RunJobsUntilFilesKeptAsync(1);
        Assert.Equal(held, Assert.Single((await ReadAsync(_mona))!.Files).Id);
    }

    [Fact]
    public async Task A_late_autosave_does_not_bring_a_removed_draft_back()
    {
        long version = await SaveAsync(_mona, "Front");
        await Drafts(_mona).DiscardDraftAsync(Here, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.DraftGone,
            () => SaveAsync(_mona, new SaveDraftForm { Place = Here, Text = "Front and", BaseVersion = version }));

        Assert.Equal(0, await DraftCountAsync());
    }

    [Fact]
    public async Task The_latest_of_two_autosaves_wins_and_an_unchanged_one_keeps_the_version()
    {
        long first = await SaveAsync(_mona, "One");
        long second = await SaveAsync(_mona, new SaveDraftForm { Place = Here, Text = "Two", BaseVersion = first });
        long stale = await SaveAsync(_mona, new SaveDraftForm { Place = Here, Text = "Three", BaseVersion = first });

        long same = await SaveAsync(_mona, new SaveDraftForm { Place = Here, Text = "Three", BaseVersion = stale });

        Assert.True(first < second && second < stale);
        Assert.Equal(stale, same);
        Assert.Equal("Three", (await ReadAsync(_mona))!.Text);
    }

    [Fact]
    public async Task Two_first_autosaves_at_once_make_one_draft()
    {
        await Task.WhenAll(SaveAsync(_mona, "One"), SaveAsync(_mona, "Two"));

        Assert.Equal(1, await DraftCountAsync());
    }

    [Fact]
    public async Task A_draft_of_the_longest_comment_is_kept_and_a_longer_one_refused()
    {
        string longest = new('ن', Comment.MAX_BODY_LENGTH);
        await SaveAsync(_mona, longest);

        Assert.Equal(longest, (await ReadAsync(_mona))!.Text);
        await TestWorkspace.AssertRefusedAsync(Refusal.CommentTooLong, () => SaveAsync(_mona, longest + "ن"));
    }

    [Fact]
    public async Task A_comment_draft_says_the_task_closed_since_it_was_started()
    {
        await SaveAsync(_mona, "Nearly");

        await _huda.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.Done }, Ct);

        Assert.True((await ReadAsync(_mona))!.IsTaskClosedSince);
    }

    [Fact]
    public async Task A_draft_started_on_a_closed_task_does_not_say_it_closed()
    {
        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = _task, Status = WorkStatus.Done }, Ct);

        await SaveAsync(_mona, "Front");

        Assert.False((await ReadAsync(_mona))!.IsTaskClosedSince);
    }

    [Fact]
    public async Task A_draft_on_a_task_no_longer_readable_is_hidden_and_returns_with_access()
    {
        TestWorkspace.Member omar = await _workspace.AddPersonAsync("Omar Haddad");
        await SaveAsync(omar, "Mine");

        await SetVisibilityAsync(ItemVisibility.Private);

        Assert.Null(await ReadAsync(omar));
        Assert.Empty(await ListAsync(omar));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => SaveAsync(omar, "More"));

        await SetVisibilityAsync(ItemVisibility.Public);

        Assert.Equal("Mine", (await ReadAsync(omar))!.Text);
        Assert.Single(await ListAsync(omar));
    }

    [Fact]
    public async Task A_deleted_tasks_draft_is_hidden_returns_on_restore_and_goes_with_a_purge()
    {
        long file = await UploadAsync(_mona, "hero.png");
        await SaveAsync(_mona, CommentWith("Here", file));
        IDeletionService deletion = _workspace.Server.Api<IDeletionService>(_workspace.Admin.Browser);
        DeletedItemForm deleted = new() { Kind = DeletedKind.Task, Id = _task };

        await deletion.DeleteTaskAsync(_task, Ct);

        Assert.Empty(await ListAsync(_mona));
        Assert.Null(await ReadAsync(_mona));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => SaveAsync(_mona, "More"));

        await deletion.RestoreAsync(deleted, Ct);

        Assert.Equal(file, Assert.Single((await ReadAsync(_mona))!.Files).Id);

        await deletion.DeleteTaskAsync(_task, Ct);
        await deletion.PurgeAsync(deleted, Ct);

        Assert.Equal(0, await DraftCountAsync());
    }

    [Fact]
    public async Task An_agent_has_no_draft_tool_and_its_saves_and_comments_leave_drafts_alone()
    {
        await UseAsync(await TestWorkspace.StartAloneAsync(postgres, ServerKind.AgentTools));
        await SaveAsync(_mona, "Mine");
        Connected connected = await _workspace.Server.Agents.ConnectAsync(_mona.Browser);
        McpClient agent = await _workspace.Server.Agents.OpenMcpAsync(connected.AccessToken);

        await agent.CallToolAsync("test_describe", new Dictionary<string, object?> { ["taskId"] = _task, ["description"] = "By agent" }, cancellationToken: Ct);
        await agent.CallToolAsync("test_comment", new Dictionary<string, object?> { ["taskId"] = _task, ["body"] = "By agent" }, cancellationToken: Ct);

        Assert.DoesNotContain(await agent.ListToolsAsync(cancellationToken: Ct), tool => tool.Name.Contains("draft", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("Mine", (await ReadAsync(_mona))!.Text);
    }

    [Fact]
    public async Task A_save_of_a_draft_tells_its_author_alone()
    {
        IChangeFeed mine = _workspace.Server.ChangeFeed(_mona.Browser);
        IChangeFeed theirs = _workspace.Server.ChangeFeed(_huda.Browser);
        ChangeSignal drafts = new();
        ChangeSignal others = new();
        ChangeSignal task = new();
        await using IAsyncDisposable watched = await mine.WatchAsync(new LiveItem(LiveItemKind.Drafts, _mona.Id), drafts.SignalAsync);
        await using IAsyncDisposable spied = await theirs.WatchAsync(new LiveItem(LiveItemKind.Drafts, _mona.Id), others.SignalAsync);
        await using IAsyncDisposable watchedTask = await theirs.WatchAsync(new LiveItem(LiveItemKind.Task, _task), task.SignalAsync);

        long file = await UploadAsync(_mona, "hero.png");
        await drafts.WaitAsync();
        await SaveAsync(_mona, CommentWith("Here", file));
        await drafts.WaitAsync();

        await others.AssertNoneAsync();
        await task.AssertNoneAsync();
    }

    private async Task SeatAsync(TestWorkspace workspace)
    {
        _workspace = workspace;
        _art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _huda = await _workspace.AddPersonToAsync("Huda Nasser", (_art, TeamRole.Member));
        _project = await _mona.CreateProjectAsync("Spring release", _art);
        _task = await _mona.QuickAddAsync(_project, "Sketch the hero");
    }

    /// <summary>Puts another server in the place of the one the test started with.</summary>
    private async Task UseAsync(TestWorkspace workspace)
    {
        await _workspace.DisposeAsync();
        await SeatAsync(workspace);
    }

    private IDraftService Drafts(TestWorkspace.Member member) => _workspace.Server.Api<IDraftService>(member.Browser);

    private ICommentService Comments(TestWorkspace.Member member) => _workspace.Server.Api<ICommentService>(member.Browser);

    private Task<long> SaveAsync(TestWorkspace.Member member, string text) =>
        SaveAsync(member, new SaveDraftForm { Place = Here, Text = text });

    private Task<long> SaveAsync(TestWorkspace.Member member, SaveDraftForm form) => Drafts(member).SaveDraftAsync(form, Ct);

    private SaveDraftForm CommentWith(string text, long file) => new() { Place = Here, Text = text, AttachmentIds = [file] };

    private async Task<DraftView?> ReadAsync(TestWorkspace.Member member) => (await Drafts(member).GetDraftAsync(Here, Ct)).Draft;

    private Task<IReadOnlyList<DraftSummary>> ListAsync(TestWorkspace.Member member) => Drafts(member).GetMyDraftsAsync(Ct);

    private Task<long> UploadAsync(TestWorkspace.Member member, string name) =>
        new AttachmentCalls(_workspace, member).UploadAsync(new AttachmentPlace { TaskId = _task, IsForComment = true }, name);

    private Task<HttpStatusCode> DownloadStatusAsync(long attachmentId) => new AttachmentCalls(_workspace, _mona).DownloadStatusAsync(attachmentId);

    private Task SetVisibilityAsync(ItemVisibility visibility) =>
        _mona.Projects.SetVisibilityAsync(new ProjectVisibilityForm { ProjectId = _project, Visibility = visibility }, Ct);

    private async Task<int> DraftCountAsync()
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        return await db.Drafts.IgnoreQueryFilters().CountAsync(Ct);
    }
}
