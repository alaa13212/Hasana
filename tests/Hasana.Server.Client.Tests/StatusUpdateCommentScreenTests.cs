using Bunit;
using Hasana.Application.Mentions;
using Hasana.Domain.Comments;
using Hasana.Application.Comments;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Domain.Projects;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Hasana.Server.Client.Tests.Extensions;

namespace Hasana.Server.Client.Tests;

public sealed class StatusUpdateCommentScreenTests : LocalisedContextBase
{
    private const long UPDATE = 31;
    private const long EARLIER = 30;

    private static readonly PersonSummary HUDA = new(10, "Huda Al-Harbi", "huda@alnoor.example");
    private static readonly PersonSummary MONA = new(8, "Mona Al-Saud", "mona@alnoor.example");

    private static readonly IReadOnlyList<CommentView> COMMENTS =
    [
        new CommentView(1, HUDA.AsActor(), "<p>Looks <strong>good</strong></p>", DefaultServerAnswers.POSTED, false, false),
        new CommentView(2, MONA.AsActor(), "<p>Mine</p>", DefaultServerAnswers.POSTED.AddHours(1), false, true),
        new CommentView(3, MONA.AsActor(), "<p>Gone</p>", DefaultServerAnswers.POSTED.AddHours(2), true, true),
    ];

    private readonly StubBrowserTextArea _textArea = new();
    private readonly StubChangeFeed _feed = new();

    public StatusUpdateCommentScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(_textArea);
        Services.AddSingleton<IChangeFeed>(_feed);
        Services.AddSingleton<TimeProvider>(new Microsoft.Extensions.Time.Testing.FakeTimeProvider(DefaultServerAnswers.POSTED));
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
    [InlineData("en", "Write a comment")]
    [InlineData("ar", "اكتب تعليقًا")]
    public void An_update_with_no_comments_shows_the_line_to_write_one_and_no_list(string code, string prompt)
    {
        UseLanguage(code);

        IRenderedComponent<StatusUpdateComments> comments = Show([]);

        Assert.Contains("sr-only", comments.Find($"#status-update-comments-heading-{UPDATE}").ClassList);
        Assert.Equal(prompt, comments.Find($"#status-update-comment-body-{UPDATE}").GetAttribute("placeholder"));
        Assert.Empty(comments.FindAll($"#status-update-comment-list-{UPDATE}"));
    }

    [Fact]
    public async Task A_comment_with_a_mention_is_sent_on_the_update_and_the_composer_empties()
    {
        UseLanguage("en");
        Server.Answer<IMentionService, IReadOnlyList<MentionSuggestion>>(service => service.SuggestAsync(default!, default),
            [new MentionSuggestion { Link = new MentionLink(MentionKind.Person, 10), Name = "هدى الحربي" }]);
        IRenderedComponent<StatusUpdateComments> comments = Show();
        comments.Find($"#status-update-comment-body-{UPDATE}").Input("Nice work ");
        _textArea.Answer = "Nice work [@هدى الحربي](hasana:person/10) ";
        await comments.InvokeAsync(() => _textArea.Started[0].Typed("@"));
        await comments.InvokeAsync(() => _textArea.Started[0].MenuKeyPressed("Enter"));

        Assert.Equal(["[@هدى الحربي](hasana:person/10) "], _textArea.Replaced);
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
    public async Task A_sent_comment_leaves_the_box_before_its_html_is_made_and_what_is_typed_from_then_on_stays_there()
    {
        TaskCompletionSource reading = new();
        _textArea.Reading = reading.Task;
        IRenderedComponent<StatusUpdateComments> comments = Show();
        await comments.Find($"#status-update-comment-body-{UPDATE}").InputAsync("First");

        Task sending = comments.Find($"#status-update-comment-form-{UPDATE}").SubmitAsync();
        Assert.Equal(string.Empty, comments.Find($"#status-update-comment-body-{UPDATE}").GetAttribute("value"));
        await comments.Find($"#status-update-comment-body-{UPDATE}").InputAsync("Second");
        reading.SetResult();
        await sending;

        Assert.Equal("First", Assert.Single(Server.Sent<IStatusUpdateCommentService, NewStatusUpdateCommentForm>(service => service.AddCommentAsync(default!, default))).Body);
        comments.WaitForAssertion(() => Assert.Equal("Second", comments.Find($"#status-update-comment-body-{UPDATE}").GetAttribute("value")));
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
    public void Deleting_restoring_and_posting_tell_the_list_of_updates_to_read_the_comments_again()
    {
        UseLanguage("en");
        int changes = 0;
        IRenderedComponent<StatusUpdateComments> comments = Show(COMMENTS, () => changes++);

        comments.Find("#delete-status-update-comment-2").Click();
        comments.WaitForAssertion(() => Assert.Equal(1, changes));
        comments.Find($"#status-update-comment-body-{UPDATE}").Input("Hello");
        comments.Find($"#status-update-comment-form-{UPDATE}").Submit();

        comments.WaitForAssertion(() => Assert.Equal(2, changes));
    }

    [Fact]
    public async Task The_Overview_reads_the_comments_of_the_updates_it_shows_in_one_call_and_again_on_a_project_change()
    {
        UseLanguage("en");
        AnswerUpdates();
        IRenderedComponent<ProjectPage> page = ShowOverview();
        page.WaitForAssertion(() => Assert.Contains("Looks", page.Find($"#status-update-comments-{UPDATE}").TextContent));

        page.Find($"#status-update-open-{EARLIER}").Click();
        page.WaitForAssertion(() => Assert.NotEmpty(page.FindAll($"#status-update-comments-{EARLIER}")));
        Server.Answer<IStatusUpdateCommentService, IReadOnlyDictionary<long, IReadOnlyList<CommentView>>>(service => service.GetCommentsAsync(default!, default),
            new Dictionary<long, IReadOnlyList<CommentView>> { [UPDATE] = [new CommentView(4, HUDA.AsActor(), "<p>Added elsewhere</p>", DefaultServerAnswers.POSTED, false, false)], [EARLIER] = [] });
        Server.Answer<IProjectOverviewService, ProjectOverview>(service => service.GetOverviewAsync(0, default), () => DefaultServerAnswers.LAUNCH_OVERVIEW with { });
        await page.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Project, DefaultServerAnswers.LAUNCH)));

        page.WaitForAssertion(() => Assert.Contains("Added elsewhere", page.Find($"#status-update-comments-{UPDATE}").TextContent));
        IReadOnlyList<long[]> reads = Server.Sent<IStatusUpdateCommentService, long[]>(service => service.GetCommentsAsync(default!, default));
        Assert.Equal([UPDATE], reads[0]);
        Assert.All(reads.Skip(1), read => Assert.Equal([UPDATE, EARLIER], read));
    }

    private void AnswerUpdates()
    {
        Server.Answer<IStatusUpdateService, StatusUpdateList>(service => service.GetStatusUpdatesAsync(0, default),
            new StatusUpdateList(true, Update(UPDATE, "Week two"), [Update(EARLIER, "Week one").Summary]));
        Server.Answer<IStatusUpdateService, StatusUpdateView>(service => service.GetStatusUpdateAsync(0, default), Update(EARLIER, "Week one"));
        Server.Answer<IStatusUpdateCommentService, IReadOnlyDictionary<long, IReadOnlyList<CommentView>>>(service => service.GetCommentsAsync(default!, default),
            new Dictionary<long, IReadOnlyList<CommentView>> { [UPDATE] = COMMENTS, [EARLIER] = [] });
    }

    private static StatusUpdateView Update(long id, string title) =>
        new(new StatusUpdateSummary(id, StatusUpdateValue.OnTrack, title, MONA, DefaultServerAnswers.POSTED.AddDays(-1), false), DefaultServerAnswers.LAUNCH, true,
            "Rig", "<p>Rig</p>", "Next", "<p>Next</p>", null);

    private IRenderedComponent<ProjectPage> ShowOverview()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(ProjectLink.OverviewPathOf(DefaultServerAnswers.LAUNCH));
        return Render<ProjectPage>(parameters => parameters.Add(project => project.ProjectId, DefaultServerAnswers.LAUNCH));
    }

    private IRenderedComponent<StatusUpdateComments> Show(IReadOnlyList<CommentView>? shown = null, Action? onChanged = null) =>
        Render<StatusUpdateComments>(parameters => parameters.Add(component => component.StatusUpdateId, UPDATE).Add(component => component.ProjectId, DefaultServerAnswers.LAUNCH)
            .Add(component => component.Comments, shown ?? COMMENTS).Add(component => component.OnChanged, onChanged ?? (() => { })));
}
