using Hasana.Application.Comments;
using Hasana.Application.Deletion;
using Hasana.Application.Inbox;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Localisation;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Domain.Inbox;
using Hasana.Domain.Localisation;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Hasana.Domain.Visibility;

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
        _private = await _mona.CreateProjectAsync("Secret", (_art, ItemVisibility.Private));
        _update = await PostAsync(_project);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Any_reader_comments_with_Mentions_and_every_reader_reads_the_comments_oldest_first()
    {
        long first = await CommentAsync(_omar, On(_update, $"Is [Sami](hasana:person/{_sami.Id}) on it?"));
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        long second = await CommentAsync(_sami, On(_update, "**Yes.**"));

        IReadOnlyList<CommentView> read = await ReadAsync(_lina, _update);

        Assert.Equal([(first, "Omar Haddad", false), (second, "Sami Nasser", false)], read.Select(comment => (comment.Id, comment.Author.Name, comment.IsOwn)));
        Assert.Contains("Sami Nasser", read[0].BodyHtml);
        Assert.Contains("<strong>Yes.</strong>", read[1].BodyHtml);
        Assert.Null(read[0].Attachments);
        foreach (string blank in new[] { "  ", "-", ">", "\u200B" })
        {
            await TestWorkspace.AssertRefusedAsync(Refusal.MissingComment, () => CommentAsync(_omar, On(_update, blank)));
            await TestWorkspace.AssertRefusedAsync(Refusal.MissingComment, () => Comments(_omar).EditCommentAsync(new EditCommentForm { CommentId = first, Body = blank }, Ct));
        }

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownStatusUpdate, () => CommentAsync(_omar, On(_update + 1000, "Hello")));
    }

    [Fact]
    public async Task A_Private_project_s_update_takes_no_comment_from_who_may_not_read_it()
    {
        long secret = await PostAsync(_private);
        long comment = await CommentAsync(_mona, On(secret, "Quiet."));

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownStatusUpdate, () => CommentAsync(_omar, On(secret, "Hello")));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownStatusUpdate, () => ReadAsync(_omar, secret));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownComment, () => Comments(_omar).DeleteCommentAsync(comment, Ct));
        Assert.Single(await ReadAsync(_sami, secret));
    }

    [Fact]
    public async Task A_Guest_who_may_read_the_project_reads_and_adds_comments()
    {
        TestWorkspace.Member guest = await _workspace.AddPersonToAsync("Gus Farouk", (_art, TeamRole.Guest));
        long secret = await PostAsync(_private);
        await CommentAsync(_mona, On(_update, "Ready."));

        long added = await CommentAsync(guest, On(_update, "Thanks."));

        Assert.Equal([("Mona Al-Saud", false), ("Gus Farouk", true)], (await ReadAsync(guest, _update)).Select(comment => (comment.Author.Name, comment.IsOwn)));
        Assert.Contains(await ReadAsync(_mona, _update), comment => comment.Id == added);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownStatusUpdate, () => CommentAsync(guest, On(secret, "Hello")));
    }

    [Fact]
    public async Task The_comments_of_several_updates_are_read_at_once_and_refused_if_any_is_out_of_sight()
    {
        long later = await PostAsync(_project);
        long secret = await PostAsync(_private);
        await CommentAsync(_omar, On(later, "Later."));

        IReadOnlyDictionary<long, IReadOnlyList<CommentView>> read = await Comments(_omar).GetCommentsAsync([_update, later], Ct);

        Assert.Equal((0, "Omar Haddad"), (read[_update].Count, Assert.Single(read[later]).Author.Name));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownStatusUpdate, () => Comments(_omar).GetCommentsAsync([_update, secret], Ct));
    }

    [Fact]
    public async Task A_Mention_of_someone_who_may_not_read_the_project_does_not_reach_their_Inbox()
    {
        long secret = await PostAsync(_private);

        await CommentAsync(_mona, On(secret, $"Ask [Omar](hasana:person/{_omar.Id}) and [Sami](hasana:person/{_sami.Id})."));

        Assert.Empty(await ToldAsync(_omar));
        Assert.Equal([NoticeKind.MentionedInStatusUpdateComment], (await ToldAsync(_sami)).Select(item => item.Kind));
    }

    [Fact]
    public async Task A_comment_tells_the_update_s_author_and_those_it_mentions_once_each_and_nobody_else()
    {
        await CommentAsync(_omar, On(_update, $"[Mona](hasana:person/{_mona.Id}), [Sami](hasana:person/{_sami.Id}) and [Art](hasana:team/{_art})."));

        InboxItemView toAuthor = Assert.Single(await ToldAsync(_mona));
        Assert.Equal((NoticeKind.MentionedInStatusUpdateComment, _project), (toAuthor.Kind, toAuthor.ProjectId));
        Assert.Contains("Spring release", toAuthor.Text);
        Assert.Equal([NoticeKind.MentionedInStatusUpdateComment], (await ToldAsync(_sami)).Select(item => item.Kind));
        Assert.Empty(await ToldAsync(_lina));
        Assert.Empty(await ToldAsync(_omar));

        await CommentAsync(_omar, On(_update, "Well done."));
        await CommentAsync(_mona, On(_update, $"Thanks [Art](hasana:team/{_art})."));

        Assert.Equal([NoticeKind.CommentedOnStatusUpdate, NoticeKind.MentionedInStatusUpdateComment], (await ToldAsync(_mona)).Select(item => item.Kind));
        Assert.Equal([NoticeKind.MentionedYourTeamInStatusUpdateComment, NoticeKind.MentionedInStatusUpdateComment], (await ToldAsync(_sami)).Select(item => item.Kind));
    }

    [Fact]
    public async Task The_notices_of_a_comment_read_in_Arabic_for_who_reads_Arabic()
    {
        await _workspace.Server.Api<IPersonLanguageService>(_mona.Browser).SaveAsync(Language.ARABIC, Ct);
        await _workspace.Server.Api<IPersonLanguageService>(_sami.Browser).SaveAsync(Language.ARABIC, Ct);

        await CommentAsync(_omar, On(_update, $"[Sami](hasana:person/{_sami.Id})"));
        await CommentAsync(_omar, On(_update, $"[Art](hasana:team/{_art})"));

        Assert.Equal([$"علّق {Isolated("Omar Haddad")} على تحديث الحالة الذي نشرته لمشروع {Isolated("Spring release")}"], (await ToldAsync(_mona)).Select(item => item.Text).Distinct());
        Assert.Equal(
            [$"ذكر {Isolated("Omar Haddad")} فريق {Isolated("Art")} في تعليق على تحديث حالة لمشروع {Isolated("Spring release")}", $"ذكرك {Isolated("Omar Haddad")} في تعليق على تحديث حالة لمشروع {Isolated("Spring release")}"],
            (await ToldAsync(_sami)).Select(item => item.Text));
    }

    [Fact]
    public async Task Only_the_author_deletes_and_restores_and_a_deleted_comment_shows_only_to_them()
    {
        long comment = await CommentAsync(_omar, On(_update, "Mine."));

        await TestWorkspace.AssertRefusedAsync(Refusal.CommentChangeNotAllowed, () => Comments(_mona).DeleteCommentAsync(comment, Ct));
        await Comments(_omar).DeleteCommentAsync(comment, Ct);

        Assert.Empty(await ReadAsync(_mona, _update));
        CommentView own = Assert.Single(await ReadAsync(_omar, _update));
        Assert.Equal((true, true), (own.IsDeleted, own.IsOwn));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownComment, () => Comments(_mona).RestoreCommentAsync(comment, Ct));

        await Comments(_omar).RestoreCommentAsync(comment, Ct);

        Assert.False(Assert.Single(await ReadAsync(_mona, _update)).IsDeleted);
    }

    [Fact]
    public async Task Only_the_author_edits_a_comment_and_only_whom_it_newly_mentions_is_told()
    {
        long comment = await CommentAsync(_omar, On(_update, "Mine."));
        int before = (await ToldAsync(_sami)).Count;
        EditCommentForm form = new() { CommentId = comment, Body = $"Ours, [Sami](hasana:person/{_sami.Id})" };

        await TestWorkspace.AssertRefusedAsync(Refusal.CommentChangeNotAllowed, () => Comments(_mona).EditCommentAsync(form, Ct));
        await Comments(_omar).EditCommentAsync(form, Ct);
        await Comments(_omar).EditCommentAsync(new EditCommentForm { CommentId = comment, Body = form.Body + "!" }, Ct);

        Assert.Equal(before + 1, (await ToldAsync(_sami)).Count);
        CommentView read = Assert.Single(await ReadAsync(_mona, _update));
        Assert.Contains("Ours", read.BodyHtml);
        Assert.NotNull(read.EditedAt);
        Assert.Null(read.Markdown);
        Assert.NotNull(Assert.Single(await ReadAsync(_omar, _update)).Markdown);
    }

    [Fact]
    public async Task A_workspace_admin_restores_anyone_s_deleted_comment_from_the_deleted_list()
    {
        long comment = await CommentAsync(_omar, On(_update, "Gone for now."));
        await Comments(_omar).DeleteCommentAsync(comment, Ct);
        IDeletionService deletion = _workspace.Server.Api<IDeletionService>(_workspace.Admin.Browser);

        DeletedItem listed = Assert.Single(await deletion.GetDeletedAsync(Ct), item => item.Kind == DeletedKind.StatusUpdateComment && item.Id == comment);
        Assert.Equal((comment, "Gone for now.", "Week one", "Omar Haddad", false), (listed.Id, listed.Name, listed.WithinName, listed.DeletedBy.Name, listed.IsWithinDeleted));

        await deletion.RestoreAsync(new DeletedItemForm { Kind = DeletedKind.StatusUpdateComment, Id = comment }, Ct);

        Assert.False(Assert.Single(await ReadAsync(_mona, _update)).IsDeleted);
        Assert.DoesNotContain(await deletion.GetDeletedAsync(Ct), item => item.Kind == DeletedKind.StatusUpdateComment && item.Id == comment);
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

    private async Task<IReadOnlyList<CommentView>> ReadAsync(TestWorkspace.Member member, long updateId) => (await Comments(member).GetCommentsAsync([updateId], Ct))[updateId];

    private Task<long> CommentAsync(TestWorkspace.Member by, NewStatusUpdateCommentForm form) => Comments(by).AddCommentAsync(form, Ct);

    private static NewStatusUpdateCommentForm On(long updateId, string body) => new() { StatusUpdateId = updateId, Body = body };

    private Task<long> PostAsync(long projectId) =>
        _workspace.Server.Api<IStatusUpdateService>(_mona.Browser).PostAsync(new NewStatusUpdateForm { ProjectId = projectId, Value = StatusUpdateValue.OnTrack, Title = "Week one" }, Ct);

    private static string Isolated(string name) => $"\u2068{name}\u2069";

    private Task<IReadOnlyList<InboxItemView>> ToldAsync(TestWorkspace.Member member) =>
        _workspace.Server.Api<IInboxService>(member.Browser).GetItemsAsync(InboxQueue.Activity, Ct);
}
