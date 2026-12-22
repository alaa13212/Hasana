using Hasana.Application.Comments;
using Hasana.Application.Localisation;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Comments;
using Hasana.Domain.Localisation;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

public sealed class CommentTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _omar = null!;
    private ICommentService _monaComments = null!;
    private ICommentService _omarComments = null!;
    private long _art;
    private long _task;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _omar = await _workspace.AddPersonAsync("Omar Haddad");
        _monaComments = _workspace.Server.Api<ICommentService>(_mona.Browser);
        _omarComments = _workspace.Server.Api<ICommentService>(_omar.Browser);
        long project = await _mona.CreateProjectAsync("Spring release", _art);
        _task = await _mona.QuickAddAsync(project, "Sketch the hero");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_comment_keeps_its_Markdown_and_shows_its_author_time_and_html_oldest_first()
    {
        _workspace.Server.Clock.Advance(TimeSpan.FromHours(1));
        long first = await CommentAsync(_monaComments, "Looks **good**");
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(5));
        long second = await CommentAsync(_omarComments, "<script>x</script> Agreed");

        IReadOnlyList<CommentView> comments = await _omarComments.GetCommentsAsync(_task, Ct);

        Assert.Equal([first, second], comments.Select(comment => comment.Id));
        Assert.Equal(("Mona Al-Saud", "<p dir=\"ltr\">Looks <strong>good</strong></p>\n", HasanaServer.START.AddHours(1)), (comments[0].Author.Name, comments[0].BodyHtml, comments[0].CreatedAt));
        Assert.Equal("<p dir=\"ltr\">Looks <strong>good</strong></p>\n", comments[0].BodyHtml);
        Assert.Equal(("Omar Haddad", HasanaServer.START.AddHours(1).AddMinutes(5)), (comments[1].Author.Name, comments[1].CreatedAt));
        Assert.Equal("<p dir=\"ltr\">&lt;script&gt;x&lt;/script&gt; Agreed</p>\n", comments[1].BodyHtml);
    }

    [Fact]
    public async Task A_comment_mentions_people_tasks_teams_and_projects_by_their_current_names()
    {
        long project = (await _mona.Tasks.GetTaskAsync(_task, Ct)).ProjectId;

        await CommentAsync(_monaComments, $"[@x](hasana:person/{_omar.Id}) [#x](hasana:task/{_task}) [x](hasana:team/{_art}) [x](hasana:project/{project})");

        string html = (await _monaComments.GetCommentsAsync(_task, Ct)).Single().BodyHtml;
        Assert.Equal(
            $"<p dir=\"ltr\"><span class=\"mention\" dir=\"auto\">Omar Haddad</span> <a href=\"/projects/{project}\" class=\"mention\" dir=\"auto\">#{_task} Sketch the hero</a> " +
            $"<a href=\"/teams/{_art}\" class=\"mention\" dir=\"auto\">Art</a> <a href=\"/projects/{project}\" class=\"mention\" dir=\"auto\">Spring release</a></p>\n",
            html);
    }

    [Fact]
    public async Task A_mention_of_an_unreadable_or_missing_item_renders_as_a_private_element_of_its_kind_with_no_words_and_the_same_in_every_language()
    {
        long secret = await _mona.CreateProjectAsync("Reorganisation", (_art, ItemVisibility.Private));
        long secretTask = await _mona.QuickAddAsync(secret, "Merge teams");
        const long missing = TestWorkspace.UNKNOWN_ID;
        string markdown = $"[@Omar](hasana:person/{missing}) [#1 Merge teams](hasana:task/{secretTask}) [Art](hasana:team/{missing}) [Reorganisation](hasana:project/{secret}) [Plan](hasana:portfolio/{missing})";
        string absent = $"[@Omar](hasana:person/{missing}) [#1 Merge teams](hasana:task/{missing}) [Art](hasana:team/{missing}) [Reorganisation](hasana:project/{missing}) [Plan](hasana:portfolio/{missing})";
        await CommentAsync(_monaComments, "Unrelated");
        await _workspace.Server.Api<IPersonLanguageService>(_omar.Browser).SaveAsync(Language.ARABIC, Ct);

        string unreadable = await _omarComments.PreviewCommentAsync(markdown, Ct);
        string gone = await _omarComments.PreviewCommentAsync(absent, Ct);

        Assert.Equal(
            "<p dir=\"ltr\"><span class=\"mention mention-private\" data-kind=\"person\"></span> <span class=\"mention mention-private\" data-kind=\"task\"></span> <span class=\"mention mention-private\" data-kind=\"team\"></span> " +
            "<span class=\"mention mention-private\" data-kind=\"project\"></span> <span class=\"mention mention-private\" data-kind=\"portfolio\"></span></p>\n",
            unreadable);
        Assert.Equal(unreadable, gone);
        Assert.Equal(unreadable, await _monaComments.PreviewCommentAsync(absent, Ct));
    }

    [Fact]
    public async Task A_mention_of_a_task_or_project_a_reader_may_read_shows_it_while_one_they_may_not_shows_as_private()
    {
        long secret = await _mona.CreateProjectAsync("Reorganisation", (_art, ItemVisibility.Private));
        long secretTask = await _mona.QuickAddAsync(secret, "Merge teams");
        string markdown = $"[x](hasana:task/{secretTask}) [x](hasana:project/{secret}) [x](hasana:task/{_task})";

        string asMember = await _monaComments.PreviewCommentAsync(markdown, Ct);
        string asOutsider = await _omarComments.PreviewCommentAsync(markdown, Ct);

        Assert.Contains($"#{secretTask} Merge teams", asMember);
        Assert.Contains("Reorganisation", asMember);
        Assert.Equal(
            $"<p dir=\"ltr\"><span class=\"mention mention-private\" data-kind=\"task\"></span> <span class=\"mention mention-private\" data-kind=\"project\"></span> <a href=\"/projects/{(await _mona.Tasks.GetTaskAsync(_task, Ct)).ProjectId}\" class=\"mention\" dir=\"auto\">#{_task} Sketch the hero</a></p>\n",
            asOutsider);
    }

    [Fact]
    public async Task A_person_who_reads_a_task_only_through_a_second_project_comments_on_it_and_mentioning_it_links_to_that_project()
    {
        long secret = await _mona.CreateProjectAsync("Reorganisation", (_art, ItemVisibility.Private));
        long open = await _mona.CreateProjectAsync("Public board", _art);
        long secretTask = await _mona.QuickAddAsync(secret, "Merge teams");
        await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = secretTask, ProjectId = open }, Ct);

        long id = await _omarComments.AddCommentAsync(new NewCommentForm { TaskId = secretTask, Body = $"See [x](hasana:task/{secretTask}) in [x](hasana:project/{secret})" }, Ct);

        CommentView comment = Assert.Single(await _omarComments.GetCommentsAsync(secretTask, Ct));
        Assert.Equal(id, comment.Id);
        Assert.Equal(
            $"<p dir=\"ltr\">See <a href=\"/projects/{open}\" class=\"mention\" dir=\"auto\">#{secretTask} Merge teams</a> in <span class=\"mention mention-private\" data-kind=\"project\"></span></p>\n",
            comment.BodyHtml);
    }

    [Fact]
    public async Task The_mentions_of_a_comment_are_recorded_by_kind_with_portfolios_accepted_as_a_target()
    {
        long id = await CommentAsync(_monaComments,
            $"[@x](hasana:person/{_omar.Id}) [x](hasana:team/{_art}) [x](hasana:portfolio/9) [@x again](hasana:person/{_omar.Id}) ![a](hasana:attachment/3)");

        IReadOnlyList<(MentionKind Kind, long TargetId)> mentions = await MentionsOfAsync(id);

        Assert.Equal([(MentionKind.Person, _omar.Id), (MentionKind.Team, _art), (MentionKind.Portfolio, 9L)], mentions);
    }

    [Fact]
    public async Task A_comment_refuses_a_blank_or_overlong_body_and_an_unknown_task()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingComment, () => CommentAsync(_monaComments, "   "));
        await TestWorkspace.AssertRefusedAsync(Refusal.CommentTooLong, () => CommentAsync(_monaComments, new string('x', Comment.MAX_BODY_LENGTH + 1)));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask,
            () => _monaComments.AddCommentAsync(new NewCommentForm { TaskId = TestWorkspace.UNKNOWN_ID, Body = "Hello" }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _monaComments.GetCommentsAsync(TestWorkspace.UNKNOWN_ID, Ct));
    }

    [Fact]
    public async Task A_preview_renders_unsaved_Markdown_the_way_a_comment_is_shown_and_refuses_an_overlong_one()
    {
        string html = await _monaComments.PreviewCommentAsync($"**hi** [@x](hasana:person/{_omar.Id}) <script>x</script>", Ct);

        Assert.Equal("<p dir=\"ltr\"><strong>hi</strong> <span class=\"mention\" dir=\"auto\">Omar Haddad</span> &lt;script&gt;x&lt;/script&gt;</p>\n", html);
        await TestWorkspace.AssertRefusedAsync(Refusal.CommentTooLong, () => _monaComments.PreviewCommentAsync(new string('x', Comment.MAX_BODY_LENGTH + 1), Ct));
    }

    [Fact]
    public async Task Anyone_who_can_read_a_task_comments_and_no_one_else_can_see_or_add_comments_on_a_private_one()
    {
        long secret = await _mona.CreateProjectAsync("Reorganisation", (_art, ItemVisibility.Private));
        long task = await _mona.QuickAddAsync(secret, "Merge teams");
        long open = await CommentAsync(_omarComments, "Hello from outside the team");

        await _monaComments.AddCommentAsync(new NewCommentForm { TaskId = task, Body = "Quiet" }, Ct);

        Assert.Equal([open], (await _monaComments.GetCommentsAsync(_task, Ct)).Select(comment => comment.Id));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _omarComments.GetCommentsAsync(task, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _omarComments.AddCommentAsync(new NewCommentForm { TaskId = task, Body = "Sneak" }, Ct));
    }

    [Fact]
    public async Task An_author_deletes_and_restores_their_own_comment_and_deleted_comments_show_only_to_them()
    {
        long id = await CommentAsync(_monaComments, "Oops");

        await _monaComments.DeleteCommentAsync(id, Ct);

        CommentView deleted = Assert.Single(await _monaComments.GetCommentsAsync(_task, Ct));
        Assert.True(deleted.IsDeleted);
        Assert.Empty(await _omarComments.GetCommentsAsync(_task, Ct));

        await _monaComments.RestoreCommentAsync(id, Ct);

        Assert.False(Assert.Single(await _monaComments.GetCommentsAsync(_task, Ct)).IsDeleted);
        Assert.False(Assert.Single(await _omarComments.GetCommentsAsync(_task, Ct)).IsDeleted);
    }

    [Fact]
    public async Task Only_the_author_deletes_or_restores_a_comment()
    {
        long id = await CommentAsync(_monaComments, "Mine");

        await TestWorkspace.AssertRefusedAsync(Refusal.CommentChangeNotAllowed, () => _omarComments.DeleteCommentAsync(id, Ct));
        await _monaComments.DeleteCommentAsync(id, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownComment, () => _omarComments.RestoreCommentAsync(id, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownComment, () => _monaComments.DeleteCommentAsync(TestWorkspace.UNKNOWN_ID, Ct));
    }

    private Task<long> CommentAsync(ICommentService author, string body) => author.AddCommentAsync(new NewCommentForm { TaskId = _task, Body = body }, Ct);

    private async Task<IReadOnlyList<(MentionKind Kind, long TargetId)>> MentionsOfAsync(long commentId)
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        List<Mention> mentions = await db.Mentions.AsNoTracking().Where(mention => mention.CommentId == commentId).OrderBy(mention => mention.Id).ToListAsync(Ct);
        return mentions.Select(mention => (mention.Kind, mention.TargetId)).ToList();
    }
}
