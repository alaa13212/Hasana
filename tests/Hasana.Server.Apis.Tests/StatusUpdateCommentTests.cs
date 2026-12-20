using Hasana.Application.Comments;
using Hasana.Application.Deletion;
using Hasana.Application.Inbox;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

public sealed class StatusUpdateCommentTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _sami = null!;
    private TestWorkspace.Member _omar = null!;
    private long _art;
    private long _project;
    private long _private;
    private long _update;

    /// <summary>Mona posts an update on Art's public project; Lina leads Studio above Art, Sami leads Art, and Omar is in no team.</summary>
    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        long studio = await _workspace.CreateTeamAsync("Studio");
        _art = await _workspace.CreateTeamAsync("Art", studio);
        _lina = await _workspace.AddPersonToAsync("Lina Farouk", (studio, TeamRole.Lead));
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _sami = await _workspace.AddPersonToAsync("Sami Nasser", (_art, TeamRole.Lead));
        _omar = await _workspace.AddPersonAsync("Omar Haddad");
        _project = await _mona.CreateProjectAsync("Spring release", _art);
        _private = await _mona.CreateProjectAsync("Secret", (_art, ProjectVisibility.Private));
        _update = await PostAsync(_project);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Any_reader_comments_with_Mentions_and_every_reader_reads_the_comments_oldest_first()
    {
        long first = await CommentAsync(_omar, On(_update, $"Is [Sami](hasana:person/{_sami.Id}) on it?"));
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        long second = await CommentAsync(_sami, On(_update, "**Yes.**"));

        IReadOnlyList<CommentView> read = await Comments(_lina).GetCommentsAsync(_update, Ct);

        Assert.Equal([(first, "Omar Haddad", false), (second, "Sami Nasser", false)], read.Select(comment => (comment.Id, comment.Author.Name, comment.IsOwn)));
        Assert.Contains("Sami Nasser", read[0].BodyHtml);
        Assert.Contains("<strong>Yes.</strong>", read[1].BodyHtml);
        Assert.Null(read[0].Attachments);
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingComment, () => CommentAsync(_omar, On(_update, "  ")));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownStatusUpdate, () => CommentAsync(_omar, On(_update + 1000, "Hello")));
    }

    [Fact]
    public async Task A_Private_project_s_update_takes_no_comment_from_who_may_not_read_it()
    {
        long secret = await PostAsync(_private);
        long comment = await CommentAsync(_mona, On(secret, "Quiet."));

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownStatusUpdate, () => CommentAsync(_omar, On(secret, "Hello")));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownStatusUpdate, () => Comments(_omar).GetCommentsAsync(secret, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownComment, () => Comments(_omar).DeleteCommentAsync(comment, Ct));
        Assert.Single(await Comments(_sami).GetCommentsAsync(secret, Ct));
    }

    [Fact]
    public async Task A_comment_tells_the_update_s_author_and_those_it_mentions_once_each_and_nobody_else()
    {
        await CommentAsync(_omar, On(_update, $"[Mona](hasana:person/{_mona.Id}), [Sami](hasana:person/{_sami.Id}) and [Art](hasana:team/{_art})."));

        InboxItemView toAuthor = Assert.Single(await ToldAsync(_mona));
        Assert.Equal((NoticeKind.CommentedOnStatusUpdate, _project), (toAuthor.Kind, toAuthor.ProjectId));
        Assert.Contains("Spring release", toAuthor.Text);
        Assert.Equal([NoticeKind.MentionedInStatusUpdateComment], (await ToldAsync(_sami)).Select(item => item.Kind));
        Assert.Empty(await ToldAsync(_lina));
        Assert.Empty(await ToldAsync(_omar));

        await CommentAsync(_mona, On(_update, $"Thanks [Art](hasana:team/{_art})."));

        Assert.Single(await ToldAsync(_mona));
        Assert.Equal([NoticeKind.MentionedYourTeamInStatusUpdateComment, NoticeKind.MentionedInStatusUpdateComment], (await ToldAsync(_sami)).Select(item => item.Kind));
    }

    [Fact]
    public async Task Only_the_author_deletes_and_restores_and_a_deleted_comment_shows_only_to_them()
    {
        long comment = await CommentAsync(_omar, On(_update, "Mine."));

        await TestWorkspace.AssertRefusedAsync(Refusal.CommentChangeNotAllowed, () => Comments(_mona).DeleteCommentAsync(comment, Ct));
        await Comments(_omar).DeleteCommentAsync(comment, Ct);

        Assert.Empty(await Comments(_mona).GetCommentsAsync(_update, Ct));
        CommentView own = Assert.Single(await Comments(_omar).GetCommentsAsync(_update, Ct));
        Assert.Equal((true, true), (own.IsDeleted, own.IsOwn));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownComment, () => Comments(_mona).RestoreCommentAsync(comment, Ct));

        await Comments(_omar).RestoreCommentAsync(comment, Ct);

        Assert.False(Assert.Single(await Comments(_mona).GetCommentsAsync(_update, Ct)).IsDeleted);
    }

    [Fact]
    public async Task A_workspace_admin_restores_anyone_s_deleted_comment_from_the_deleted_list()
    {
        long comment = await CommentAsync(_omar, On(_update, "Gone for now."));
        await Comments(_omar).DeleteCommentAsync(comment, Ct);
        IDeletionService deletion = _workspace.Server.Api<IDeletionService>(_workspace.Admin.Browser);

        DeletedItem listed = Assert.Single(await deletion.GetDeletedAsync(Ct), item => item.Kind == DeletedKind.StatusUpdateComment);
        Assert.Equal((comment, "Gone for now.", "Week one", "Omar Haddad", false), (listed.Id, listed.Name, listed.WithinName, listed.DeletedBy.Name, listed.IsWithinDeleted));

        await deletion.RestoreAsync(new DeletedItemForm { Kind = DeletedKind.StatusUpdateComment, Id = comment }, Ct);

        Assert.False(Assert.Single(await Comments(_mona).GetCommentsAsync(_update, Ct)).IsDeleted);
        Assert.DoesNotContain(await deletion.GetDeletedAsync(Ct), item => item.Kind == DeletedKind.StatusUpdateComment);
    }

    [Fact]
    public async Task Deleting_the_update_takes_its_comments_with_it()
    {
        await CommentAsync(_omar, On(_update, "Standing."));
        await Comments(_omar).DeleteCommentAsync(await CommentAsync(_omar, On(_update, "Deleted.")), Ct);

        await _workspace.Server.Api<IStatusUpdateService>(_mona.Browser).DeleteAsync(_update, Ct);

        await using HasanaDbContext db = _workspace.OpenDatabase();
        Assert.False(await db.StatusUpdateComments.AnyAsync(comment => comment.StatusUpdateId == _update, Ct));
    }

    [Fact]
    public async Task Commenting_deleting_and_restoring_reach_who_watches_the_project()
    {
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_sami.Browser).WatchAsync(new LiveItem(LiveItemKind.Project, _project), signal.SignalAsync);

        long comment = await CommentAsync(_omar, On(_update, "Live."));
        await signal.WaitAsync();
        await Comments(_omar).DeleteCommentAsync(comment, Ct);
        await signal.WaitAsync();
        await Comments(_omar).RestoreCommentAsync(comment, Ct);
        await signal.WaitAsync();
    }

    private IStatusUpdateCommentService Comments(TestWorkspace.Member member) => _workspace.Server.Api<IStatusUpdateCommentService>(member.Browser);

    private Task<long> CommentAsync(TestWorkspace.Member by, NewStatusUpdateCommentForm form) => Comments(by).AddCommentAsync(form, Ct);

    private static NewStatusUpdateCommentForm On(long updateId, string body) => new() { StatusUpdateId = updateId, Body = body };

    private Task<long> PostAsync(long projectId) =>
        _workspace.Server.Api<IStatusUpdateService>(_mona.Browser).PostAsync(new NewStatusUpdateForm { ProjectId = projectId, Value = StatusUpdateValue.OnTrack, Title = "Week one" }, Ct);

    private Task<IReadOnlyList<InboxItemView>> ToldAsync(TestWorkspace.Member member) =>
        _workspace.Server.Api<IInboxService>(member.Browser).GetItemsAsync(InboxQueue.Activity, Ct);
}
