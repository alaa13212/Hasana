using Bunit;
using Hasana.Application.Comments;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class StatusUpdateCommentScreenTests : LocalisedContextBase
{
    private const long UPDATE = 31;

    private static readonly PersonSummary HUDA = new(10, "Huda Al-Harbi", "huda@alnoor.example");
    private static readonly PersonSummary MONA = new(8, "Mona Al-Saud", "mona@alnoor.example");

    private readonly StubChangeFeed _feed = new();

    public StatusUpdateCommentScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IChangeFeed>(_feed);
        Services.AddSingleton<TimeProvider>(new Microsoft.Extensions.Time.Testing.FakeTimeProvider(DefaultServerAnswers.POSTED));
        Server.Answer<IStatusUpdateCommentService, IReadOnlyList<CommentView>>(service => service.GetCommentsAsync(0, default),
        [
            new CommentView(1, HUDA, "<p>Looks <strong>good</strong></p>", DefaultServerAnswers.POSTED, false, false),
            new CommentView(2, MONA, "<p>Mine</p>", DefaultServerAnswers.POSTED.AddHours(1), false, true),
            new CommentView(3, MONA, "<p>Gone</p>", DefaultServerAnswers.POSTED.AddHours(2), true, true),
        ]);
    }

    [Theory]
    [InlineData("en", "Comments", "This comment was deleted.", "Delete", "Restore", "Comment")]
    [InlineData("ar", "التعليقات", "حُذف هذا التعليق.", "حذف", "استعادة", "تعليق")]
    public void The_comments_show_oldest_first_with_delete_and_restore_for_the_author_s_own(string code, string heading, string deleted, string delete, string restore, string add)
    {
        UseLanguage(code);

        IRenderedComponent<StatusUpdateComments> comments = Show();

        Assert.Equal(heading, comments.Find($"#status-update-comments-heading-{UPDATE}").TextContent);
        Assert.Equal(["Huda Al-Harbi", "Mona Al-Saud", "Mona Al-Saud"], comments.FindAll($"#status-update-comment-list-{UPDATE} .font-medium").Select(name => name.TextContent));
        Assert.Contains("<strong>good</strong>", comments.Markup);
        Assert.Equal(deleted, comments.Find("#status-update-comment-deleted-3").TextContent);
        Assert.DoesNotContain("Gone", comments.Markup);
        Assert.Equal(["delete-status-update-comment-2", "restore-status-update-comment-3"],
            comments.FindAll($"#status-update-comment-list-{UPDATE} button").Select(button => button.Id));
        Assert.StartsWith(delete, comments.Find("#delete-status-update-comment-2").TextContent.Trim());
        Assert.StartsWith(restore, comments.Find("#restore-status-update-comment-3").TextContent.Trim());
        Assert.Equal(add, comments.Find($"#status-update-comment-form-{UPDATE} button[type=submit]").TextContent.Trim());
        AssertFitsAPhone(comments);
    }

    [Theory]
    [InlineData("en", "No comments yet.")]
    [InlineData("ar", "لا توجد تعليقات بعد.")]
    public void An_update_with_no_comments_says_so(string code, string none)
    {
        UseLanguage(code);
        Server.Answer<IStatusUpdateCommentService, IReadOnlyList<CommentView>>(service => service.GetCommentsAsync(0, default), []);

        Assert.Contains(none, Show().Find($"#status-update-comments-{UPDATE}").TextContent);
    }

    [Fact]
    public void A_comment_with_a_mention_is_sent_on_the_update_and_the_composer_empties()
    {
        UseLanguage("en");
        IRenderedComponent<StatusUpdateComments> comments = Show();
        comments.Find($"#status-update-comment-body-{UPDATE}").Input("Nice work ");
        comments.Find($"#status-update-mention-{UPDATE}-open").Click();
        comments.Find($"#status-update-mention-{UPDATE}-insert").Click();

        comments.Find($"#status-update-comment-form-{UPDATE}").Submit();

        comments.WaitForAssertion(() =>
        {
            NewStatusUpdateCommentForm sent = Assert.Single(Server.Sent<IStatusUpdateCommentService, NewStatusUpdateCommentForm>(service => service.AddCommentAsync(default!, default)));
            Assert.Equal((UPDATE, "Nice work [@هدى الحربي](hasana:person/10)"), (sent.StatusUpdateId, sent.Body.Trim()));
        });
        comments.WaitForAssertion(() => Assert.Equal(string.Empty, comments.Find($"#status-update-comment-body-{UPDATE}").GetAttribute("value") ?? string.Empty));
    }

    [Fact]
    public void The_author_deletes_and_restores_their_own_comment()
    {
        IRenderedComponent<StatusUpdateComments> comments = Show();

        comments.Find("#delete-status-update-comment-2").Click();
        comments.Find("#restore-status-update-comment-3").Click();

        comments.WaitForAssertion(() => Assert.Equal([2L], Server.Sent<IStatusUpdateCommentService, long>(service => service.DeleteCommentAsync(0, default))));
        comments.WaitForAssertion(() => Assert.Equal([3L], Server.Sent<IStatusUpdateCommentService, long>(service => service.RestoreCommentAsync(0, default))));
    }

    [Fact]
    public void A_refused_comment_says_why()
    {
        UseLanguage("en");
        Server.Refuse<IStatusUpdateCommentService>(service => service.AddCommentAsync(default!, default), Refusal.UnknownStatusUpdate);
        IRenderedComponent<StatusUpdateComments> comments = Show();
        comments.Find($"#status-update-comment-body-{UPDATE}").Input("Hello");

        comments.Find($"#status-update-comment-form-{UPDATE}").Submit();

        comments.WaitForAssertion(() => Assert.Contains("role=\"alert\"", comments.Find($"#status-update-comment-form-{UPDATE}").OuterHtml));
    }

    [Fact]
    public async Task A_comment_someone_else_adds_shows_while_the_update_is_open()
    {
        IRenderedComponent<StatusUpdateComments> comments = Show();
        Server.Answer<IStatusUpdateCommentService, IReadOnlyList<CommentView>>(service => service.GetCommentsAsync(0, default),
            [new CommentView(4, HUDA, "<p>Added elsewhere</p>", DefaultServerAnswers.POSTED, false, false)]);

        await comments.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Project, DefaultServerAnswers.LAUNCH)));

        comments.WaitForAssertion(() => Assert.Contains("Added elsewhere", comments.Markup));
    }

    private IRenderedComponent<StatusUpdateComments> Show() =>
        Render<StatusUpdateComments>(parameters => parameters.Add(component => component.StatusUpdateId, UPDATE).Add(component => component.ProjectId, DefaultServerAnswers.LAUNCH));
}
