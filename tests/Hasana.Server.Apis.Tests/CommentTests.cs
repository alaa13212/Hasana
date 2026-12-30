using Hasana.Application.Attachments;
using Hasana.Application.Comments;
using Hasana.Application.Inbox;
using Hasana.Application.Localisation;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Comments;
using Hasana.Domain.Inbox;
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
    public async Task A_comment_takes_a_hundred_files_and_links_together()
    {
        long file = await new AttachmentCalls(_workspace, _mona).UploadAsync(new AttachmentPlace { TaskId = _task, IsForComment = true }, "hero.png");
        NewCommentForm form = new() { TaskId = _task, Body = "All of it", AttachmentIds = [file], Links = Enumerable.Range(1, 100).Select(number => new NewLinkForm { Url = $"https://example.com/{number}" }).ToList() };

        await TestWorkspace.AssertRefusedAsync(Refusal.TooManyCommentAttachments, () => _monaComments.AddCommentAsync(form, Ct));
        Assert.Empty(await _monaComments.GetCommentsAsync(_task, Ct));

        form.Links.RemoveAt(0);
        await _monaComments.AddCommentAsync(form, Ct);
        Assert.Equal(100, Assert.Single(await _monaComments.GetCommentsAsync(_task, Ct)).Attachments!.Count);
    }

    [Fact]
    public async Task A_comment_mentions_people_tasks_teams_and_projects_by_their_current_names()
    {
        long project = (await _mona.Tasks.GetTaskAsync(_task, Ct)).ProjectId;

        await CommentAsync(_monaComments, $"[@x](hasana:person/{_omar.Id}) [#x](hasana:task/{_task}) [x](hasana:team/{_art}) [x](hasana:project/{project})");

        string html = (await _monaComments.GetCommentsAsync(_task, Ct)).Single().BodyHtml;
        Assert.Equal(
            $"<p dir=\"ltr\"><a href=\"/people/{_omar.Id}\" class=\"mention\" data-kind=\"person\" dir=\"auto\">Omar Haddad</a> <a href=\"/projects/{project}?task={_task}\" class=\"mention\" data-kind=\"task\" dir=\"auto\">#{_task} Sketch the hero</a> " +
            $"<a href=\"/teams/{_art}\" class=\"mention\" data-kind=\"team\" dir=\"auto\">Art</a> <a href=\"/projects/{project}\" class=\"mention\" data-kind=\"project\" dir=\"auto\">Spring release</a></p>\n",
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
        await _workspace.Server.Api<IPersonLanguageService>(_omar.Browser).SaveAsync(Language.ARABIC, Ct);

        await CommentAsync(_monaComments, markdown);
        await CommentAsync(_monaComments, absent);

        IReadOnlyList<CommentView> asOutsider = await _omarComments.GetCommentsAsync(_task, Ct);
        string unreadable = asOutsider[0].BodyHtml;

        Assert.Equal(
            "<p dir=\"ltr\"><span class=\"mention mention-private\" data-kind=\"person\"></span> <span class=\"mention mention-private\" data-kind=\"task\"></span> <span class=\"mention mention-private\" data-kind=\"team\"></span> " +
            "<span class=\"mention mention-private\" data-kind=\"project\"></span> <span class=\"mention mention-private\" data-kind=\"portfolio\"></span></p>\n",
            unreadable);
        Assert.Equal(unreadable, asOutsider[1].BodyHtml);
        Assert.Equal(unreadable, (await _monaComments.GetCommentsAsync(_task, Ct))[1].BodyHtml);
    }

    [Fact]
    public async Task A_mention_of_a_task_or_project_a_reader_may_read_shows_it_while_one_they_may_not_shows_as_private()
    {
        long secret = await _mona.CreateProjectAsync("Reorganisation", (_art, ItemVisibility.Private));
        long secretTask = await _mona.QuickAddAsync(secret, "Merge teams");
        string markdown = $"[x](hasana:task/{secretTask}) [x](hasana:project/{secret}) [x](hasana:task/{_task})";

        await CommentAsync(_monaComments, markdown);

        string asMember = Assert.Single(await _monaComments.GetCommentsAsync(_task, Ct)).BodyHtml;
        string asOutsider = Assert.Single(await _omarComments.GetCommentsAsync(_task, Ct)).BodyHtml;

        Assert.Contains($"#{secretTask} Merge teams", asMember);
        Assert.Contains("Reorganisation", asMember);
        Assert.Equal(
            $"<p dir=\"ltr\"><span class=\"mention mention-private\" data-kind=\"task\"></span> <span class=\"mention mention-private\" data-kind=\"project\"></span> <a href=\"/projects/{(await _mona.Tasks.GetTaskAsync(_task, Ct)).ProjectId}?task={_task}\" class=\"mention\" data-kind=\"task\" dir=\"auto\">#{_task} Sketch the hero</a></p>\n",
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
            $"<p dir=\"ltr\">See <a href=\"/projects/{open}?task={secretTask}\" class=\"mention\" data-kind=\"task\" dir=\"auto\">#{secretTask} Merge teams</a> in <span class=\"mention mention-private\" data-kind=\"project\"></span></p>\n",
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
    public async Task An_author_edits_their_comment_and_everyone_reads_the_new_words_and_when()
    {
        long comment = await CommentAsync(_monaComments, "Looks **good**");
        CommentView own = Assert.Single(await _monaComments.GetCommentsAsync(_task, Ct));
        Assert.Equal(("Looks **good**", null), (own.Markdown, own.EditedAt));
        Assert.Null(Assert.Single(await _omarComments.GetCommentsAsync(_task, Ct)).Markdown);

        await _monaComments.EditCommentAsync(To(comment, "Looks **good**"), Ct);
        Assert.Null(Assert.Single(await _monaComments.GetCommentsAsync(_task, Ct)).EditedAt);
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(5));
        await _monaComments.EditCommentAsync(To(comment, "Looks _better_"), Ct);

        CommentView read = Assert.Single(await _omarComments.GetCommentsAsync(_task, Ct));
        Assert.Equal(("<p dir=\"ltr\">Looks <em>better</em></p>\n", HasanaServer.START.AddMinutes(5)), (read.BodyHtml, read.EditedAt!.Value));
        Assert.Equal(HasanaServer.START, read.CreatedAt);
    }

    [Fact]
    public async Task An_edit_tells_only_whom_the_comment_did_not_mention_before()
    {
        TestWorkspace.Member huda = await _workspace.AddPersonAsync("Huda Karim");
        long comment = await CommentAsync(_monaComments, $"[Omar](hasana:person/{_omar.Id})");

        await _monaComments.EditCommentAsync(To(comment, $"[Omar](hasana:person/{_omar.Id}) and [Huda](hasana:person/{huda.Id})"), Ct);

        Assert.Equal([(MentionKind.Person, _omar.Id), (MentionKind.Person, huda.Id)], await MentionsOfAsync(comment));
        Assert.Single(await MentionsToldAsync(_omar));
        Assert.Single(await MentionsToldAsync(huda));
        await _monaComments.EditCommentAsync(To(comment, "Nobody"), Ct);
        Assert.Empty(await MentionsOfAsync(comment));
    }

    [Fact]
    public async Task Only_the_author_edits_a_comment_that_stands_and_never_to_nothing()
    {
        long comment = await CommentAsync(_monaComments, "Mine");

        await TestWorkspace.AssertRefusedAsync(Refusal.CommentChangeNotAllowed, () => _omarComments.EditCommentAsync(To(comment, "Theirs"), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingComment, () => _monaComments.EditCommentAsync(To(comment, "  "), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownComment, () => _monaComments.EditCommentAsync(To(comment + 100, "What"), Ct));
        await _monaComments.DeleteCommentAsync(comment, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownComment, () => _monaComments.EditCommentAsync(To(comment, "Back"), Ct));
    }

    [Fact]
    public async Task A_comment_that_shows_nothing_is_neither_added_nor_edited_to()
    {
        string[] blanks = ["-", ">", "#", "- [ ]", "1.", "---", "\u00A0", "&nbsp;", "\u200B", "> \u200B\u2060\n\n- &#8203;", "```\n```", "[](https://example.com)", "|  |\n|--|"];
        long comment = await CommentAsync(_monaComments, "Mine");

        foreach (string blank in blanks)
        {
            await TestWorkspace.AssertRefusedAsync(Refusal.MissingComment, () => CommentAsync(_monaComments, blank));
            await TestWorkspace.AssertRefusedAsync(Refusal.MissingComment, () => _monaComments.EditCommentAsync(To(comment, blank), Ct));
        }

        Assert.Equal("Mine", Assert.Single(await _monaComments.GetCommentsAsync(_task, Ct)).Markdown);
    }

    [Fact]
    public async Task A_comment_may_be_a_sign_a_mention_or_a_file_alone()
    {
        long secret = await _mona.CreateProjectAsync("Reorganisation", (_art, ItemVisibility.Private));
        foreach (string body in new[] { "\U0001F44D", "42", "?", "`x`", "\\-", $"- [x](hasana:project/{secret})" })
            await _monaComments.EditCommentAsync(To(await CommentAsync(_monaComments, "Mine"), body), Ct);

        long file = await new AttachmentCalls(_workspace, _mona).UploadAsync(new AttachmentPlace { TaskId = _task, IsForComment = true }, "hero.png");
        long withFile = await _monaComments.AddCommentAsync(new NewCommentForm { TaskId = _task, Body = "-", AttachmentIds = [file] }, Ct);
        await _monaComments.EditCommentAsync(To(withFile, "Look"), Ct);
        await _monaComments.EditCommentAsync(To(withFile, string.Empty), Ct);

        IAttachmentService files = _workspace.Server.Api<IAttachmentService>(_mona.Browser);
        foreach (string body in new[] { "-", $"![](hasana:attachment/{file})" })
        {
            await _monaComments.EditCommentAsync(To(withFile, body), Ct);
            await TestWorkspace.AssertRefusedAsync(Refusal.LastInComment, () => files.RemoveAsync(file, Ct));
        }

        await _monaComments.EditCommentAsync(To(withFile, "Look"), Ct);
        await files.RemoveAsync(file, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingComment, () => _monaComments.EditCommentAsync(To(withFile, "-"), Ct));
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

    private static EditCommentForm To(long id, string body) => new() { CommentId = id, Body = body };

    private async Task<List<InboxItemView>> MentionsToldAsync(TestWorkspace.Member member) =>
        (await _workspace.Server.Api<IInboxService>(member.Browser).GetItemsAsync(InboxQueue.Activity, Ct)).Where(item => item.Kind == NoticeKind.MentionedYou).ToList();

    private async Task<IReadOnlyList<(MentionKind Kind, long TargetId)>> MentionsOfAsync(long commentId)
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        List<Mention> mentions = await db.Mentions.AsNoTracking().Where(mention => mention.CommentId == commentId).OrderBy(mention => mention.Id).ToListAsync(Ct);
        return mentions.Select(mention => (mention.Kind, mention.TargetId)).ToList();
    }
}
