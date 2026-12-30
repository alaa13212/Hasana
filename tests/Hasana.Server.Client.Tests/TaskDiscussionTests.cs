using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Activity;
using Hasana.Application.Comments;
using Hasana.Application.Drafts;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Domain.Activity;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Localisation;
using Hasana.Server.Client.Offline;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Time.Testing;
using Hasana.Server.Client.Tests.Extensions;

namespace Hasana.Server.Client.Tests;

public sealed class TaskDiscussionTests : LocalisedContextBase
{
    private const long TASK = DefaultServerAnswers.SETUP_TASK;

    private readonly StubChangeFeed _feed = new();
    private readonly StubBrowserTextArea _textArea = new();
    private readonly FakeTimeProvider _clock = new(DefaultServerAnswers.POSTED.AddHours(3));

    public TaskDiscussionTests()
    {
        Services.AddSingleton<IBrowserTextArea>(_textArea);
        Services.AddSingleton<IChangeFeed>(_feed);
        Services.AddSingleton<TimeProvider>(_clock);
        _clock.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("riyadh", TimeSpan.FromHours(3), "Riyadh", "Riyadh"));
    }

    [Theory]
    [InlineData("en", "Activity", "Comments", "All activity", "Reviews", "Comment")]
    [InlineData("ar", "النشاط", "التعليقات", "كل النشاط", "المراجعات", "تعليق")]
    public void Comments_speak_the_interface_language(string code, string heading, string comments, string all, string reviews, string submit)
    {
        UseLanguage(code);

        IRenderedComponent<TaskFeed> list = ShowComments();

        Assert.Equal(heading, list.Find("h3").TextContent.Trim());
        Assert.Equal([comments, reviews, all], list.FindAll("#feed-mode input").Select(mode => mode.GetAttribute("aria-label")));
        Assert.Equal(submit, ShowComposer().Find("#comment-form button[type=submit]").TextContent);
        AssertFitsAPhone(list);
    }

    [Fact]
    public void A_comment_shows_its_author_as_typed_its_body_as_html_and_its_relative_time_with_the_absolute_time_in_the_browser_time_zone()
    {
        UseLanguage("en");

        IRenderedComponent<TaskFeed> list = ShowComments();

        IElement first = list.FindAll("#task-feed li.feed-comment")[0];
        Assert.Equal("هدى الحربي", first.QuerySelector("bdi[dir=auto]")!.TextContent);
        Assert.Equal("<p>Looks <strong>good</strong></p>", first.QuerySelector(".rich-text")!.InnerHtml);
        IElement time = first.QuerySelector("time")!;
        Assert.Equal("3 hours ago", time.TextContent);
        Assert.Equal("8 Dec 12:00 PM", PlainSpaces(time.GetAttribute("title")));
        Assert.Equal("2026-12-08T09:00:00.0000000+00:00", time.GetAttribute("datetime"));
    }

    [Fact]
    public void A_comment_with_no_comments_yet_says_so()
    {
        UseLanguage("en");
        Server.Answer<ICommentService, IReadOnlyList<CommentView>>(service => service.GetCommentsAsync(0, default), Array.Empty<CommentView>());

        IRenderedComponent<TaskFeed> list = ShowComments();

        Server.AnswerActivity([]);
        list.Render(parameters => parameters.Add(component => component.TaskId, TASK + 1));

        Assert.Equal("No comments yet.", list.Find("p.text-muted").TextContent);
    }

    [Fact]
    public void Writing_a_comment_sends_it_and_clears_the_box()
    {
        UseLanguage("en");
        IRenderedComponent<CommentComposer> list = ShowComposer();

        list.Find("#comment-body").Input("Great work @team");
        list.Find("#comment-form").Submit();

        Assert.Equal([(TASK, "Great work @team")],
            Server.Sent<ICommentService, NewCommentForm>(service => service.AddCommentAsync(default!, default))
                .Select(form => (form.TaskId, form.Body)));
        Assert.Equal(string.Empty, list.Find("#comment-body").GetAttribute("value"));
    }

    [Fact]
    public void A_blank_comment_is_refused_where_it_was_written_and_not_sent()
    {
        UseLanguage("en");
        IRenderedComponent<CommentComposer> list = ShowComposer();

        list.Find("#comment-form").Submit();

        Assert.Empty(Server.CallsTo<ICommentService>(service => service.AddCommentAsync(default!, default)));
        Assert.Contains("Write a comment", list.Markup);
    }

    [Fact]
    public void Only_a_comments_author_is_offered_delete_and_a_deleted_comment_offers_restore()
    {
        UseLanguage("en");
        IRenderedComponent<TaskFeed> list = ShowComments();
        Assert.Empty(list.FindAll("#delete-comment-1"));

        Server.Answer<ICommentService, IReadOnlyList<CommentView>>(service => service.GetCommentsAsync(0, default),
            [DefaultServerAnswers.COMMENTS[0], DefaultServerAnswers.COMMENTS[1] with { IsDeleted = true }]);
        list.Find("#delete-comment-2").Click();

        Assert.Equal([2L], Server.Sent<ICommentService, long>(service => service.DeleteCommentAsync(0, default)));
        Assert.Equal("This comment was deleted.", list.Find("#comment-deleted-2").TextContent);
        Server.Answer<ICommentService, IReadOnlyList<CommentView>>(service => service.GetCommentsAsync(0, default), DefaultServerAnswers.COMMENTS);
        list.Find("#restore-comment-2").Click();
        Assert.Equal([2L], Server.Sent<ICommentService, long>(service => service.RestoreCommentAsync(0, default)));
        Assert.Empty(list.FindAll("#restore-comment-2"));
    }

    [Fact]
    public void A_refused_delete_says_why_and_leaves_the_comment()
    {
        UseLanguage("en");
        Server.Refuse<ICommentService>(service => service.DeleteCommentAsync(0, default), Refusal.CommentChangeNotAllowed);
        AnswerOwnComment();
        IRenderedComponent<TaskFeed> list = ShowComments();

        list.Find("#delete-comment-2").Click();

        Assert.Contains("Only a comment's author can edit it. They can delete it too, and for a rule's comment, anyone who works on its team's projects can. A workspace admin can also restore it.", list.Find("#comment-2 [role=alert]").TextContent);
        Assert.Empty(list.FindAll("#comment-deleted-2"));

        list.Find("#edit-comment-2").Click();
        Assert.Empty(list.FindAll("[role=alert]"));
    }

    [Fact]
    public async Task A_delete_refused_for_no_connection_loses_its_refusal_once_there_is_one()
    {
        IConnection connection = Services.GetRequiredService<IConnection>();
        Server.Refuse<ICommentService>(service => service.DeleteCommentAsync(0, default), Refusal.NoConnection);
        AnswerOwnComment();
        IRenderedComponent<TaskFeed> list = ShowComments();
        await list.InvokeAsync(connection.Lose);
        list.Find("#delete-comment-2").Click();
        Assert.NotEmpty(list.FindAll("#comment-2 [role=alert]"));

        await list.InvokeAsync(connection.Answer);

        list.WaitForAssertion(() => Assert.Empty(list.FindAll("#comment-2 [role=alert]")));
        Assert.Single(Server.CallsTo<ICommentService>(service => service.DeleteCommentAsync(0, default)));
    }

    [Fact]
    public async Task A_comment_shows_before_the_server_answers_and_empties_the_box()
    {
        UseLanguage("en");
        _textArea.Html = "<p><strong>Great</strong></p>";
        TaskCompletionSource<long> adding = Server.Hold<ICommentService, long>(service => service.AddCommentAsync(default!, default));
        IRenderedComponent<TaskPane> pane = ShowPane();

        pane.Find("#comment-body").Input("**Great**");
        pane.Find("#comment-form").Submit();

        Assert.Contains("<strong>Great</strong>", LastComment(pane).InnerHtml);
        Assert.Contains(DefaultServerAnswers.ADMIN.Name, LastComment(pane).TextContent);
        Assert.Empty(LastComment(pane).QuerySelectorAll(".comment-actions"));
        Assert.Equal(string.Empty, pane.Find("#comment-body").GetAttribute("value"));

        CommentView added = new(9, ActorSummary.Of(DefaultServerAnswers.ADMIN), "<p>Great</p>", DefaultServerAnswers.POSTED.AddDays(9), IsDeleted: false, IsOwn: true) { Markdown = "**Great**" };
        Server.Answer<ICommentService, IReadOnlyList<CommentView>>(service => service.GetCommentsAsync(0, default), [.. DefaultServerAnswers.COMMENTS, added]);
        await pane.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Task, TASK)));
        Assert.Equal(DefaultServerAnswers.COMMENTS.Count + 1, pane.FindAll("#task-feed .feed-comment").Count);
        adding.SetResult(9);

        pane.WaitForAssertion(() => Assert.Empty(pane.FindAll("#comment-form button[type=submit][disabled]")));
        Assert.Equal(DefaultServerAnswers.COMMENTS.Count + 1, pane.FindAll("#task-feed .feed-comment").Count);
    }

    [Fact]
    public async Task A_sent_comment_leaves_the_box_before_its_html_is_made_and_what_is_typed_from_then_on_stays_there()
    {
        UseLanguage("en");
        TaskCompletionSource reading = new();
        _textArea.Reading = reading.Task;
        _textArea.Html = "<p>First</p>";
        IRenderedComponent<TaskPane> pane = ShowPane();
        pane.Find("#comment-body").Input("First");

        Task sending = pane.Find("#comment-form").SubmitAsync();
        Assert.Equal(string.Empty, pane.Find("#comment-body").GetAttribute("value"));
        await pane.Find("#comment-body").InputAsync("Second");
        _clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Empty(Server.CallsTo<IDraftService>(service => service.SaveDraftAsync(default!, default)));
        reading.SetResult();
        await sending;

        Assert.Equal("First", Assert.Single(Server.Sent<ICommentService, NewCommentForm>(service => service.AddCommentAsync(default!, default))).Body);
        pane.WaitForAssertion(() => Assert.Equal("Second", pane.Find("#comment-body").GetAttribute("value")));
    }

    [Fact]
    public async Task A_quote_asked_for_before_the_draft_is_in_the_box_follows_the_draft_once_it_is()
    {
        UseLanguage("en");
        TaskCompletionSource<FoundDraft> restoring = Server.Hold<IDraftService, FoundDraft>(service => service.GetDraftAsync(default, default));
        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(shown => shown.TaskId, TASK).AddCascadingValue(DefaultServerAnswers.ADMIN));
        await pane.WaitForElement("#quote-comment-1").ClickAsync();

        restoring.SetResult(new FoundDraft(new DraftView("Kept", 1, false, [], [])));

        pane.WaitForAssertion(() => Assert.StartsWith("Kept\n\n> Looks good\n\n[@", pane.Find("#comment-body").GetAttribute("value"), StringComparison.Ordinal));
    }

    [Fact]
    public void A_refused_comment_goes_and_its_words_come_back_before_those_typed_since()
    {
        UseLanguage("en");
        TaskCompletionSource<long> adding = Server.Hold<ICommentService, long>(service => service.AddCommentAsync(default!, default));
        IRenderedComponent<TaskPane> pane = ShowPane();
        pane.Find("#comment-body").Input("First");
        pane.Find("#comment-form").Submit();
        Assert.Equal(DefaultServerAnswers.COMMENTS.Count + 1, pane.FindAll("#task-feed .feed-comment").Count);
        pane.Find("#comment-body").Input("Second");

        adding.SetException(new RefusedException(Refusal.UnknownTask));

        pane.WaitForAssertion(() => Assert.Equal("First\n\nSecond", pane.Find("#comment-body").GetAttribute("value")));
        Assert.Equal(DefaultServerAnswers.COMMENTS.Count, pane.FindAll("#task-feed .feed-comment").Count);
        Assert.Single(pane.FindAll("#comment-form [role=alert]"));
    }

    [Theory]
    [InlineData("en", "Quote", "Quote and answer")]
    [InlineData("ar", "اقتباس", "اقتباس كلام")]
    public void A_comment_of_someone_else_is_quoted_after_what_is_written_with_its_author_mentioned(string code, string text, string label)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = ShowPane();
        Assert.Empty(pane.FindAll("#quote-comment-2"));
        pane.Find("#comment-body").Input("Hello");
        IElement quote = pane.Find("#quote-comment-1");
        Assert.Equal(text, quote.TextContent.Trim());
        Assert.StartsWith(label, quote.GetAttribute("aria-label"), StringComparison.Ordinal);

        quote.Click();

        ActorSummary author = DefaultServerAnswers.COMMENTS[0].Author;
        pane.WaitForAssertion(() => Assert.Equal($"Hello\n\n> Looks good\n\n[@{author.Name}](hasana:person/{author.Id})\u00A0", pane.Find("#comment-body").GetAttribute("value")));
    }

    [Theory]
    [InlineData("<blockquote><p>Old</p></blockquote><p>New <em>words</em>!</p><ul><li>1 &lt; 2</li><li>*b*</li></ul>", "New words! 1 \\< 2 \\*b\\*")]
    [InlineData("<p>See <a href=\"/projects/1?task=7\" class=\"mention\" data-kind=\"task\" dir=\"auto\">#7 Secret [x]</a> now</p>", "See [#7 Secret \\[x\\]](hasana:task/7) now")]
    [InlineData("<p>- not a list</p>", "\\- not a list")]
    public void A_quote_keeps_the_words_as_they_read_and_mentions_as_mentions(string html, string quoted)
    {
        NavigationManager navigation = Services.GetRequiredService<NavigationManager>();

        Assert.Equal($"> {quoted}", navigation.QuoteOf(DefaultServerAnswers.COMMENTS[0] with { Author = ActorSummary.FORMER_ASANA_USER, BodyHtml = html }, Services.GetRequiredService<IStringLocalizer<Strings>>()));
    }

    [Theory]
    [InlineData("en", "See Private task and Private project")]
    [InlineData("ar", "See مهمة خاصة and مشروع خاص")]
    public void A_quote_holds_the_words_that_stand_for_private_items(string code, string quoted)
    {
        UseLanguage(code);
        const string html = "<p>See <span class=\"mention mention-private\" data-kind=\"task\"></span> and <span class=\"mention mention-private\" data-kind=\"project\"></span></p>";
        Server.Answer<ICommentService, IReadOnlyList<CommentView>>(service => service.GetCommentsAsync(0, default), [DefaultServerAnswers.COMMENTS[0] with { BodyHtml = html }]);
        IRenderedComponent<TaskPane> pane = ShowPane();

        pane.Find("#quote-comment-1").Click();

        pane.WaitForAssertion(() => Assert.StartsWith($"> {quoted}\n\n[@", pane.Find("#comment-body").GetAttribute("value"), StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("en", "Edit", "edited")]
    [InlineData("ar", "تعديل", "معدَّل")]
    public void The_author_edits_a_comment_where_it_stands_and_sees_it_before_the_server_answers(string code, string edit, string edited)
    {
        UseLanguage(code);
        _textArea.Html = "<p>Better</p>";
        AnswerOwnComment();
        TaskCompletionSource<object?> saving = Server.Hold<ICommentService>(service => service.EditCommentAsync(default!, default));
        IRenderedComponent<TaskFeed> feed = ShowComments();
        Assert.Empty(feed.FindAll("#edit-comment-1"));
        Assert.Equal(edit, feed.Find("#edit-comment-2").TextContent.Trim());

        feed.Find("#edit-comment-2").Click();
        Assert.Equal("Mine", feed.Find("#comment-edit-2").GetAttribute("value"));
        AssertFitsAPhone(feed);
        feed.Find("#comment-edit-2").Input("Better");
        feed.Find("#comment-edit-2-form").Submit();

        Assert.Contains("<p>Better</p>", LastComment(feed).InnerHtml);
        Assert.Equal(edited, feed.Find("#comment-edited-2").TextContent);
        Assert.True(feed.Find(".comment-editor").HasAttribute("hidden"));
        saving.SetResult(null);
        feed.WaitForAssertion(() => Assert.Empty(feed.FindAll(".comment-editor")));
        EditCommentForm sent = Assert.Single(Server.Sent<ICommentService, EditCommentForm>(service => service.EditCommentAsync(default!, default)));
        Assert.Equal((2L, "Better"), (sent.CommentId, sent.Body));
    }

    [Fact]
    public void An_edit_to_nothing_is_refused_before_it_is_sent()
    {
        UseLanguage("en");
        AnswerOwnComment();
        IRenderedComponent<TaskFeed> feed = ShowComments();
        feed.Find("#edit-comment-2").Click();

        feed.Find("#comment-edit-2").Input(string.Empty);
        feed.Find("#comment-edit-2-form").Submit();

        feed.WaitForAssertion(() => Assert.Contains("Write a comment.", feed.Find("#comment-edit-2-form").TextContent, StringComparison.Ordinal));
        Assert.Empty(Server.CallsTo<ICommentService>(service => service.EditCommentAsync(default!, default)));
    }

    [Fact]
    public void A_refused_edit_takes_the_words_back_into_the_editor()
    {
        UseLanguage("en");
        _textArea.Html = "<p>Better</p>";
        AnswerOwnComment();
        Server.Refuse<ICommentService>(service => service.EditCommentAsync(default!, default), Refusal.UnknownComment);
        IRenderedComponent<TaskFeed> feed = ShowComments();
        feed.Find("#edit-comment-2").Click();
        feed.Find("#comment-edit-2").Input("Better");

        feed.Find("#comment-edit-2-form").Submit();

        Assert.False(feed.Find(".comment-editor").HasAttribute("hidden"));
        Assert.Equal("Better", feed.Find("#comment-edit-2").GetAttribute("value"));
        Assert.Single(feed.FindAll(".comment-editor [role=alert]"));
        feed.Find("#comment-edit-2-cancel").Click();
        Assert.Contains("<p>Mine</p>", LastComment(feed).InnerHtml);
        Assert.Empty(feed.FindAll("#comment-edited-2"));
    }

    [Fact]
    public void Escape_closes_the_editor_of_a_comment_only_while_nothing_was_changed()
    {
        UseLanguage("en");
        AnswerOwnComment();
        IRenderedComponent<TaskFeed> feed = ShowComments();
        feed.Find("#edit-comment-2").Click();
        feed.Find("#comment-edit-2").Input("Better");
        feed.Find(".comment-editor").KeyDown("Escape");
        Assert.Single(feed.FindAll(".comment-editor"));

        feed.Find("#comment-edit-2").Input("Mine");
        feed.Find(".comment-editor").KeyDown("Escape");

        Assert.Empty(feed.FindAll(".comment-editor"));
        Assert.Empty(Server.CallsTo<ICommentService>(service => service.EditCommentAsync(default!, default)));
    }

    [Fact]
    public void A_deleted_comment_goes_before_the_server_answers()
    {
        UseLanguage("en");
        TaskCompletionSource<object?> deleting = Server.Hold<ICommentService>(service => service.DeleteCommentAsync(0, default));
        IRenderedComponent<TaskFeed> feed = ShowComments();

        feed.Find("#delete-comment-2").Click();
        Assert.Single(feed.FindAll("#comment-deleted-2"));
        deleting.SetException(new RefusedException(Refusal.UnknownComment));

        feed.WaitForAssertion(() => Assert.Empty(feed.FindAll("#comment-deleted-2")));
        Assert.Contains("<p>Mine</p>", LastComment(feed).InnerHtml);
    }

    [Fact]
    public async Task A_refresh_shows_the_comments_added_since()
    {
        UseLanguage("en");
        IRenderedComponent<TaskFeed> list = ShowComments();

        Server.Answer<ICommentService, IReadOnlyList<CommentView>>(service => service.GetCommentsAsync(0, default),
            [.. DefaultServerAnswers.COMMENTS, DefaultServerAnswers.COMMENTS[0] with { Id = 3, BodyHtml = "<p>Added elsewhere</p>" }]);
        await list.InvokeAsync(list.Instance.RefreshAsync);

        Assert.Contains("Added elsewhere", list.Markup);
    }

    [Theory]
    [InlineData("en", "person", "Private person")]
    [InlineData("en", "task", "Private task")]
    [InlineData("en", "team", "Private team")]
    [InlineData("en", "project", "Private project")]
    [InlineData("en", "portfolio", "Private portfolio")]
    [InlineData("ar", "person", "شخص خاص")]
    [InlineData("ar", "task", "مهمة خاصة")]
    [InlineData("ar", "team", "فريق خاص")]
    [InlineData("ar", "project", "مشروع خاص")]
    [InlineData("ar", "portfolio", "محفظة خاصة")]
    public void A_private_mention_the_server_leaves_empty_shows_its_kind_in_the_interface_language(string code, string kind, string expected)
    {
        UseLanguage(code);
        Server.Answer<ICommentService, IReadOnlyList<CommentView>>(service => service.GetCommentsAsync(0, default),
            [.. DefaultServerAnswers.COMMENTS, DefaultServerAnswers.COMMENTS[0] with { Id = 3, BodyHtml = $"<p>See <span class=\"mention mention-private\" data-kind=\"{kind}\"></span></p>" }]);

        IRenderedComponent<TaskFeed> list = ShowComments();

        Assert.Equal($"<p>See <span class=\"mention mention-private\" data-kind=\"{kind}\" dir=\"auto\">{expected}</span></p>", list.FindAll("#task-feed li.feed-comment")[1].QuerySelector(".rich-text")!.InnerHtml);
    }

    [Theory]
    [InlineData("en", new[] { "Mona Al-Saud created the task", "Mona Al-Saud renamed the task from “Sketch” to “Sketch the hero”" })]
    [InlineData("ar", new[] { "Mona Al-Saud أنشأ المهمة", "Mona Al-Saud غيّر اسم المهمة من «Sketch» إلى «Sketch the hero»" })]
    public void Activity_reads_as_who_did_what_in_the_interface_language(string code, string[] expectedEnds)
    {
        UseLanguage(code);

        IRenderedComponent<TaskFeed> list = ShowActivity();

        string[] sentences = list.FindAll("#task-feed li.feed-change .activity-text").Select(text => text.TextContent.Trim()).ToArray();
        Assert.Equal(7, sentences.Length);
        Assert.Equal(expectedEnds, sentences[..2]);
        AssertFitsAPhone(list);
    }

    [Fact]
    public void Every_kind_of_activity_has_a_sentence_with_its_details_in_English()
    {
        UseLanguage("en");

        IRenderedComponent<TaskFeed> list = ShowActivity();

        Assert.Equal(
            [
                "Mona Al-Saud created the task",
                "Mona Al-Saud renamed the task from “Sketch” to “Sketch the hero”",
                "Mona Al-Saud changed the description",
                "Mona Al-Saud changed the status from To do to In progress",
                "هدى الحربي added the subtask “Outline”",
                "هدى الحربي assigned the task to Mona Al-Saud",
                "Mona Al-Saud reordered the subtask “Outline”",
            ],
            list.FindAll("#task-feed li.feed-change .activity-text").Select(text => text.TextContent.Trim()));
    }

    [Theory]
    [InlineData("en", new[]
    {
        "Mona Al-Saud set the field “Size” to “Large”",
        "Mona Al-Saud cleared the field “Notes”",
        "Mona Al-Saud added the tag “Urgent”",
        "Mona Al-Saud removed the tag “Urgent”",
        "Mona Al-Saud added the task to the project “Ideas”",
        "Mona Al-Saud removed the task from the project “Ideas”",
        "Mona Al-Saud moved the task to the section “Review” in “Launch”",
        "Mona Al-Saud moved the task out of any section in “Launch”",
    })]
    [InlineData("ar", new[]
    {
        "Mona Al-Saud ضبط الحقل «Size» على «Large»",
        "Mona Al-Saud مسح الحقل «Notes»",
        "Mona Al-Saud أضاف الوسم «Urgent»",
        "Mona Al-Saud أزال الوسم «Urgent»",
        "Mona Al-Saud أضاف المهمة إلى المشروع «Ideas»",
        "Mona Al-Saud أزال المهمة من المشروع «Ideas»",
        "Mona Al-Saud نقل المهمة إلى القسم «Review» في «Launch»",
        "Mona Al-Saud نقل المهمة إلى خارج الأقسام في «Launch»",
    })]
    public void Activity_has_a_sentence_for_every_change_to_fields_tags_projects_and_places_in_both_languages(string code, string[] expected)
    {
        UseLanguage(code);
        PersonSummary mona = new(8, "Mona Al-Saud", "mona@alnoor.example");
        Server.AnswerActivity([
            new ActivityView(mona.AsActor(), DefaultServerAnswers.POSTED, ActivityKind.HomeMoved, "Launch", null, null),
            new ActivityView(mona.AsActor(), DefaultServerAnswers.POSTED, ActivityKind.HomeMoved, "Launch", "Review", null),
            new ActivityView(mona.AsActor(), DefaultServerAnswers.POSTED, ActivityKind.HomeRemoved, "Ideas", null, null),
            new ActivityView(mona.AsActor(), DefaultServerAnswers.POSTED, ActivityKind.HomeAdded, null, "Ideas", null),
            new ActivityView(mona.AsActor(), DefaultServerAnswers.POSTED, ActivityKind.TagRemoved, "Urgent", null, null),
            new ActivityView(mona.AsActor(), DefaultServerAnswers.POSTED, ActivityKind.TagAdded, null, "Urgent", null),
            new ActivityView(mona.AsActor(), DefaultServerAnswers.POSTED, ActivityKind.FieldCleared, "Notes", null, null),
            new ActivityView(mona.AsActor(), DefaultServerAnswers.POSTED, ActivityKind.FieldSet, "Size", "Large", null),
        ]);

        IRenderedComponent<TaskFeed> list = ShowActivity();

        Assert.Equal(expected, list.FindAll("#task-feed li.feed-change .activity-text").Select(text => text.TextContent.Trim()));
        Assert.Equal(["Mona Al-Saud", "Size", "Large"], list.FindAll("#task-feed li.feed-change .activity-text")[0].QuerySelectorAll("bdi").Select(name => name.TextContent));
    }

    [Fact]
    public void Activity_shows_the_names_people_typed_as_user_text_and_not_as_interface_words()
    {
        UseLanguage("en");

        IRenderedComponent<TaskFeed> list = ShowActivity();

        string[][] typed = list.FindAll("#task-feed li.feed-change .activity-text").Select(text => text.QuerySelectorAll("bdi").Select(name => name.TextContent).ToArray()).ToArray();
        Assert.Equal(
            [
                ["Mona Al-Saud"],
                ["Mona Al-Saud", "Sketch", "Sketch the hero"],
                ["Mona Al-Saud"],
                ["Mona Al-Saud"],
                ["هدى الحربي", "Outline"],
                ["هدى الحربي", "Mona Al-Saud"],
                ["Mona Al-Saud", "Outline"],
            ],
            typed);
    }

    [Fact]
    public void Activity_shows_each_time_relative_to_the_clock_with_the_absolute_time_on_hover()
    {
        UseLanguage("en");

        IRenderedComponent<TaskFeed> list = ShowActivity();

        IElement oldest = list.FindAll("#task-feed li.feed-change time")[0];
        Assert.Equal("3 hours ago", oldest.TextContent);
        Assert.Equal("8 Dec 12:00 PM", PlainSpaces(oldest.GetAttribute("title")));
    }

    [Fact]
    public void Comments_mode_keeps_the_changes_that_matter_most_between_the_comments_in_order_of_time()
    {
        UseLanguage("en");

        IRenderedComponent<TaskFeed> list = ShowComments();

        Assert.Equal(["feed-change", "feed-comment", "feed-comment", "feed-change", "feed-change"], KindsOf(list));
        Assert.Equal(3, list.FindAll(".activity-text").Count);
        list.Find("#feed-mode-All").Change("on");
        Assert.Equal(9, KindsOf(list).Count);
    }

    [Theory]
    [InlineData("en", "Show earlier (150 left)")]
    [InlineData("ar", "عرض الأقدم (المتبقي 150)")]
    public void A_long_feed_draws_its_newest_entries_after_a_control_that_says_how_many_are_left(string code, string more)
    {
        UseLanguage(code);
        AnswerComments(250);

        IRenderedComponent<TaskFeed> list = ShowComments();

        Assert.Equal(BodiesOf(151, 250), ShownBodiesOf(list));
        IElement control = list.Find("#task-feed-more");
        Assert.Equal(more, control.TextContent.Trim());
        Assert.True(control.HasAttribute("data-works-offline"));
        Assert.Equal(["task-feed-more", "task-feed"], list.FindAll("#task-feed-more, #task-feed").Select(element => element.Id));
        AssertFitsAPhone(list);
    }

    [Fact]
    public void Showing_earlier_entries_moves_focus_to_the_oldest_shown_until_all_show_in_order_of_time()
    {
        UseLanguage("en");
        StubBrowserElements elements = new();
        Services.AddSingleton<IBrowserElements>(elements);
        AnswerComments(250);
        IRenderedComponent<TaskFeed> list = ShowComments();

        list.Find("#task-feed-more").Click();

        Assert.Equal(BodiesOf(51, 250), ShownBodiesOf(list));
        Assert.Equal("Show earlier (50 left)", list.Find("#task-feed-more").TextContent.Trim());
        list.Find("#task-feed-more").Click();
        Assert.Equal(BodiesOf(1, 250), ShownBodiesOf(list));
        Assert.Empty(list.FindAll("#task-feed-more"));
        Assert.Equal([("task-feed", 0), ("task-feed", 0)], elements.FocusedRows);
    }

    [Fact]
    public async Task A_new_comment_joins_a_long_feed_at_once_and_takes_no_entry_away()
    {
        UseLanguage("en");
        AnswerComments(250);
        IRenderedComponent<TaskFeed> list = ShowComments();

        AnswerComments(251);
        await list.InvokeAsync(list.Instance.RefreshAsync);

        Assert.Equal(BodiesOf(151, 251), ShownBodiesOf(list));
        Assert.Equal("Show earlier (150 left)", list.Find("#task-feed-more").TextContent.Trim());
    }

    [Fact]
    public void Another_mode_or_task_starts_again_with_the_newest_entries()
    {
        UseLanguage("en");
        AnswerComments(250);
        IRenderedComponent<TaskFeed> list = ShowComments();
        list.Find("#task-feed-more").Click();

        list.Find("#feed-mode-All").Change("on");
        Assert.Equal(BodiesOf(151, 250), ShownBodiesOf(list));

        AnswerComments(20);
        list.Render(parameters => parameters.Add(component => component.TaskId, TASK + 1));
        Assert.Equal(BodiesOf(1, 20), ShownBodiesOf(list));

        AnswerComments(400);
        list.Render(parameters => parameters.Add(component => component.TaskId, TASK + 2));
        Assert.Equal(BodiesOf(301, 400), ShownBodiesOf(list));
    }

    [Fact]
    public async Task A_feed_that_empties_and_fills_again_still_draws_only_its_newest_entries()
    {
        UseLanguage("en");
        AnswerComments(250);
        IRenderedComponent<TaskFeed> list = ShowComments();

        AnswerComments(0);
        await list.InvokeAsync(list.Instance.RefreshAsync);
        AnswerComments(250);
        await list.InvokeAsync(list.Instance.RefreshAsync);

        Assert.Equal(BodiesOf(151, 250), ShownBodiesOf(list));
    }

    [Fact]
    public void A_feed_of_a_hundred_entries_shows_them_all_and_no_control()
    {
        UseLanguage("en");
        AnswerComments(100);

        IRenderedComponent<TaskFeed> list = ShowComments();

        Assert.Equal(BodiesOf(1, 100), ShownBodiesOf(list));
        Assert.Empty(list.FindAll("#task-feed-more"));
    }

    [Theory]
    [InlineData("en", "Show earlier changes")]
    [InlineData("ar", "عرض التغييرات الأقدم")]
    public void Earlier_changes_are_offered_where_they_are_missing_and_read_page_by_page(string code, string offer)
    {
        UseLanguage(code);
        StubBrowserElements elements = new();
        Services.AddSingleton<IBrowserElements>(elements);
        AnswerLongHistory();

        IRenderedComponent<TaskFeed> list = ShowComments();

        Assert.Equal(["feed-comment", "feed-earlier", .. Enumerable.Repeat("feed-change", 20), "feed-comment"], KindsOf(list));
        Assert.Equal(offer, list.Find("#task-feed-earlier").TextContent.Trim());
        AssertFitsAPhone(list);

        list.Find("#task-feed-earlier").Click();
        Assert.Equal(["feed-comment", "feed-earlier", .. Enumerable.Repeat("feed-change", 40), "feed-comment"], KindsOf(list));
        list.Find("#task-feed-earlier").Click();
        Assert.Equal([.. Enumerable.Repeat("feed-change", 5), "feed-comment", .. Enumerable.Repeat("feed-change", 40), "feed-comment"], KindsOf(list));
        Assert.Empty(list.FindAll("#task-feed-earlier"));
        Assert.Equal([(FeedMode.Comments, 26L), (FeedMode.Comments, 6L)], PagesAsked());
        Assert.Equal(["task-feed-earlier", "activity-1"], elements.FocusedIfLost);
    }

    [Fact]
    public async Task What_was_shown_of_earlier_changes_stays_when_the_feed_is_read_again()
    {
        UseLanguage("en");
        AnswerLongHistory();
        IRenderedComponent<TaskFeed> list = ShowComments();
        list.Find("#task-feed-earlier").Click();

        await list.InvokeAsync(list.Instance.RefreshAsync);

        Assert.Equal(40, list.FindAll("#task-feed .feed-change").Count);
        Assert.Equal([(FeedMode.Comments, 26L), (FeedMode.Comments, 26L)], PagesAsked());
    }

    [Fact]
    public void Earlier_changes_that_are_refused_leave_the_feed_as_it_is_with_the_reason()
    {
        UseLanguage("en");
        AnswerLongHistory();
        Server.Refuse<ITaskActivityService, ActivityPage<ActivityView>>(service => service.GetActivityAsync(default!, default), Refusal.NoConnection);
        IRenderedComponent<TaskFeed> list = ShowComments();

        list.Find("#task-feed-earlier").Click();

        list.WaitForAssertion(() => Assert.NotEmpty(list.FindAll("#task-feed-section [role=alert]")));
        Assert.Equal(20, list.FindAll("#task-feed .feed-change").Count);
        Assert.Single(list.FindAll("#task-feed-earlier"));
    }

    [Fact]
    public void The_reviews_show_their_changes_however_many_others_came_since()
    {
        UseLanguage("en");
        ActivityView review = DefaultServerAnswers.ACTIVITY[^1] with { Id = 1, Kind = ActivityKind.ReviewChanged };
        Server.AnswerActivity([.. Enumerable.Range(0, 30).Select(index => DefaultServerAnswers.ACTIVITY[^1] with { Id = 40 - index, At = review.At.AddMinutes(60 - index) }), review]);
        IRenderedComponent<TaskFeed> list = ShowComments();

        list.Find("#feed-mode-Reviews").Change("on");

        Assert.Equal(["feed-change"], KindsOf(list));
        Assert.Empty(list.FindAll("#task-feed-earlier"));
        Assert.Empty(PagesAsked());
    }

    private IEnumerable<(FeedMode, long?)> PagesAsked() =>
        Server.Sent<ITaskActivityService, TaskActivityQuery>(service => service.GetActivityAsync(default!, default)).Select(query => (query.Mode, query.Before?.EntryId));

    /// <summary>Answers a history of 45 changes a minute apart, a comment after the fifth and one after the last.</summary>
    private void AnswerLongHistory()
    {
        Server.AnswerActivity(Enumerable.Range(0, 45).Select(index => DefaultServerAnswers.ACTIVITY[^1] with { Id = 45 - index, At = DefaultServerAnswers.POSTED.AddMinutes(45 - index) }).ToList());
        Server.Answer<ICommentService, IReadOnlyList<CommentView>>(service => service.GetCommentsAsync(0, default),
        [
            DefaultServerAnswers.COMMENTS[0] with { Id = 1, CreatedAt = DefaultServerAnswers.POSTED.AddMinutes(5.5) },
            DefaultServerAnswers.COMMENTS[0] with { Id = 2, CreatedAt = DefaultServerAnswers.POSTED.AddMinutes(50) },
        ]);
    }

    private static IEnumerable<string> BodiesOf(int first, int last) => Enumerable.Range(first, last - first + 1).Select(id => $"Comment {id}.");

    private static IEnumerable<string> ShownBodiesOf(IRenderedComponent<TaskFeed> list) => list.FindAll("#task-feed > li .rich-text").Select(body => body.TextContent);

    private static List<string> KindsOf(IRenderedComponent<TaskFeed> list) =>
        list.FindAll("#task-feed > li").Select(row => row.ClassList.Single(name => name.StartsWith("feed-", StringComparison.Ordinal))).ToList();

    /// <summary>Answers a feed of <paramref name="count" /> comments, a second apart, and no changes.</summary>
    private void AnswerComments(int count)
    {
        Server.AnswerActivity([]);
        Server.Answer<ICommentService, IReadOnlyList<CommentView>>(service => service.GetCommentsAsync(0, default),
            Enumerable.Range(1, count).Select(id => DefaultServerAnswers.COMMENTS[0] with { Id = id, BodyHtml = $"<p>Comment {id}.</p>", CreatedAt = DefaultServerAnswers.POSTED.AddSeconds(id) }).ToList());
    }

    private IRenderedComponent<TaskFeed> ShowComments() => Render<TaskFeed>(parameters => parameters.Add(component => component.TaskId, TASK));

    private IRenderedComponent<CommentComposer> ShowComposer() => Render<CommentComposer>(parameters => parameters
        .Add(component => component.TaskId, TASK)
        .Add(component => component.ProjectId, DefaultServerAnswers.LAUNCH)
        .Add(component => component.Add, (_, send) => send()));

    private IRenderedComponent<TaskPane> ShowPane() =>
        WaitUntilEditable(Render<TaskPane>(parameters => parameters.Add(pane => pane.TaskId, TASK).AddCascadingValue(DefaultServerAnswers.ADMIN)));

    private void AnswerOwnComment() =>
        Server.Answer<ICommentService, IReadOnlyList<CommentView>>(service => service.GetCommentsAsync(0, default), [DefaultServerAnswers.COMMENTS[0], DefaultServerAnswers.COMMENTS[1] with { Markdown = "Mine" }]);

    private static IElement LastComment(IRenderedComponent<IComponent> shown) => shown.FindAll("#task-feed .feed-comment")[^1];

    /// <summary>The feed of a task with every change in it.</summary>
    private IRenderedComponent<TaskFeed> ShowActivity()
    {
        IRenderedComponent<TaskFeed> feed = ShowComments();
        feed.Find("#feed-mode-All").Change("on");
        return feed;
    }
}
