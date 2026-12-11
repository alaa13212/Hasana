using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Activity;
using Hasana.Application.Comments;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Activity;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class TaskDiscussionTests : LocalisedContextBase
{
    private const long TASK = StubProjectService.SETUP_TASK;

    private readonly StubCommentService _comments = new();
    private readonly StubTaskActivityService _activity = new();
    private readonly StubTaskService _tasks = new();
    private readonly StubChangeFeed _feed = new();
    private readonly FakeTimeProvider _clock = new(StubCommentService.POSTED.AddHours(3));

    public TaskDiscussionTests()
    {
        Services.AddSingleton<ICommentService>(_comments);
        Services.AddSingleton<ITaskActivityService>(_activity);
        Services.AddSingleton<ITaskService>(_tasks);
        Services.AddSingleton<ITeamService>(new StubTeamService());
        Services.AddSingleton<IProjectService>(new StubProjectService());
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IChangeFeed>(_feed);
        Services.AddSingleton<TimeProvider>(_clock);
        _clock.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("riyadh", TimeSpan.FromHours(3), "Riyadh", "Riyadh"));
    }

    [Theory]
    [InlineData("en", "Comments", "Comment")]
    [InlineData("ar", "التعليقات", "تعليق")]
    public void Comments_speak_the_interface_language(string code, string heading, string submit)
    {
        UseLanguage(code);

        IRenderedComponent<CommentList> list = ShowComments();

        Assert.Equal(heading, list.Find("h3").TextContent.Trim());
        Assert.Equal(submit, list.Find("#comment-form button[type=submit]").TextContent);
        AssertFitsAPhone(list);
    }

    [Fact]
    public void A_comment_shows_its_author_as_typed_its_body_as_html_and_its_relative_time_with_the_absolute_time_in_the_browser_time_zone()
    {
        UseLanguage("en");

        IRenderedComponent<CommentList> list = ShowComments();

        IElement first = list.FindAll("#comment-list li")[0];
        Assert.Equal("هدى الحربي", first.QuerySelector("bdi[dir=auto]")!.TextContent);
        Assert.Equal("<p>Looks <strong>good</strong></p>", first.QuerySelector(".rich-text")!.InnerHtml);
        IElement time = first.QuerySelector("time")!;
        Assert.Equal("3 hours ago", time.TextContent);
        Assert.Equal("8 Dec 2026 12:00 PM", PlainSpaces(time.GetAttribute("title")));
        Assert.Equal("2026-12-08T09:00:00.0000000+00:00", time.GetAttribute("datetime"));
    }

    [Fact]
    public void A_comment_with_no_comments_yet_says_so()
    {
        UseLanguage("en");
        _comments.Comments.Clear();

        IRenderedComponent<CommentList> list = ShowComments();

        Assert.Equal("No comments yet.", list.Find("p.text-muted").TextContent);
    }

    [Fact]
    public void Writing_a_comment_sends_it_and_clears_the_box_and_shows_the_comments_again()
    {
        UseLanguage("en");
        IRenderedComponent<CommentList> list = ShowComments();

        list.Find("#comment-body").Input("Great work @team");
        list.Find("#comment-form").Submit();

        Assert.Equal([(TASK, "Great work @team")], _comments.Added.Select(form => (form.TaskId, form.Body)));
        Assert.Equal(string.Empty, list.Find("#comment-body").GetAttribute("value"));
    }

    [Fact]
    public void A_blank_comment_is_refused_where_it_was_written_and_not_sent()
    {
        UseLanguage("en");
        IRenderedComponent<CommentList> list = ShowComments();

        list.Find("#comment-form").Submit();

        Assert.Empty(_comments.Added);
        Assert.Contains("Write a comment", list.Markup);
    }

    [Fact]
    public void Only_a_comments_author_is_offered_delete_and_a_deleted_comment_offers_restore()
    {
        UseLanguage("en");
        IRenderedComponent<CommentList> list = ShowComments();
        Assert.Empty(list.FindAll("#delete-comment-1"));

        list.Find("#delete-comment-2").Click();

        Assert.Equal([2L], _comments.Deleted);
        Assert.Equal("This comment was deleted.", list.Find("#comment-deleted-2").TextContent);
        list.Find("#restore-comment-2").Click();
        Assert.Equal([2L], _comments.Restored);
        Assert.Empty(list.FindAll("#restore-comment-2"));
    }

    [Fact]
    public void A_refused_delete_says_why_and_leaves_the_comment()
    {
        UseLanguage("en");
        _comments.Refusal = Refusal.CommentChangeNotAllowed;
        IRenderedComponent<CommentList> list = ShowComments();

        list.Find("#delete-comment-2").Click();

        Assert.Contains("Only a comment's author can delete or restore it.", list.Find("[role=alert]").TextContent);
        Assert.Empty(list.FindAll("#comment-deleted-2"));
    }

    [Fact]
    public async Task Another_persons_change_to_the_task_reloads_the_comments()
    {
        UseLanguage("en");
        IRenderedComponent<CommentList> list = ShowComments();

        _comments.Comments.Add(_comments.Comments[0] with { Id = 3, BodyHtml = "<p>Added elsewhere</p>" });
        await list.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Task, TASK)));

        Assert.Contains("Added elsewhere", list.Markup);
    }

    [Fact]
    public void A_mention_is_picked_from_people_teams_projects_and_the_projects_tasks_and_added_to_the_comment_as_a_Hasana_link()
    {
        UseLanguage("en");
        IRenderedComponent<CommentList> list = ShowComments();

        list.Find("#mention-open").Click();
        Assert.Equal(["Person", "Team", "Project", "Task"], list.FindAll("#mention-kind option").Select(option => option.TextContent));
        list.Find("#mention-insert").Click();
        list.Find("#mention-kind").Change("2");
        list.Find("#mention-insert").Click();
        list.Find("#mention-kind").Change("3");
        list.Find("#mention-target").Change("1");
        list.Find("#mention-insert").Click();

        Assert.Equal("[@هدى الحربي](hasana:person/10) [أفكار](hasana:project/2) [#22 Review shots](hasana:task/22) ", list.Find("#comment-body").GetAttribute("value"));
    }

    [Fact]
    public void A_mention_picker_whose_project_is_refused_shows_the_refusal_and_still_offers_people_teams_and_projects_but_no_tasks()
    {
        UseLanguage("en");
        IRenderedComponent<CommentList> list = Render<CommentList>(parameters => parameters
            .Add(component => component.TaskId, TASK)
            .Add(component => component.ProjectId, StubProjectService.LAUNCH + 1));

        list.Find("#mention-open").Click();

        Assert.Contains("role=\"alert\"", list.Markup);
        Assert.NotEmpty(list.FindAll("#mention-target option"));
        list.Find("#mention-kind").Change("2");
        Assert.NotEmpty(list.FindAll("#mention-target option"));
        list.Find("#mention-kind").Change("3");
        Assert.Empty(list.FindAll("#mention-target option"));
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
        _comments.Comments.Add(_comments.Comments[0] with { Id = 3, BodyHtml = $"<p>See <span class=\"mention mention-private\" data-kind=\"{kind}\"></span></p>" });

        IRenderedComponent<CommentList> list = ShowComments();

        Assert.Equal($"<p>See <span class=\"mention mention-private\">{expected}</span></p>", list.FindAll("#comment-list li")[2].QuerySelector(".rich-text")!.InnerHtml);
    }

    [Theory]
    [InlineData("en", new[] { "Mona Al-Saud created the task", "Mona Al-Saud renamed the task from “Sketch” to “Sketch the hero”" })]
    [InlineData("ar", new[] { "Mona Al-Saud أنشأ المهمة", "Mona Al-Saud غيّر اسم المهمة من «Sketch» إلى «Sketch the hero»" })]
    public void Activity_reads_as_who_did_what_in_the_interface_language(string code, string[] expectedEnds)
    {
        UseLanguage(code);

        IRenderedComponent<ActivityList> list = ShowActivity();

        string[] sentences = list.FindAll("#activity-list li .activity-text").Select(text => text.TextContent.Trim()).ToArray();
        Assert.Equal(7, sentences.Length);
        Assert.Equal(expectedEnds, new[] { sentences[^1], sentences[^2] });
        AssertFitsAPhone(list);
    }

    [Fact]
    public void Every_kind_of_activity_has_a_sentence_with_its_details_in_English()
    {
        UseLanguage("en");

        IRenderedComponent<ActivityList> list = ShowActivity();

        Assert.Equal(
            [
                "Mona Al-Saud reordered the subtask “Outline”",
                "هدى الحربي assigned the task to Mona Al-Saud",
                "هدى الحربي added the subtask “Outline”",
                "Mona Al-Saud changed the status from To do to In progress",
                "Mona Al-Saud changed the description",
                "Mona Al-Saud renamed the task from “Sketch” to “Sketch the hero”",
                "Mona Al-Saud created the task",
            ],
            list.FindAll("#activity-list li .activity-text").Select(text => text.TextContent.Trim()));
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
        _activity.History.Clear();
        _activity.History.AddRange(
        [
            new ActivityView(mona, StubCommentService.POSTED, ActivityKind.FieldSet, "Size", "Large", null),
            new ActivityView(mona, StubCommentService.POSTED, ActivityKind.FieldCleared, "Notes", null, null),
            new ActivityView(mona, StubCommentService.POSTED, ActivityKind.TagAdded, null, "Urgent", null),
            new ActivityView(mona, StubCommentService.POSTED, ActivityKind.TagRemoved, "Urgent", null, null),
            new ActivityView(mona, StubCommentService.POSTED, ActivityKind.HomeAdded, null, "Ideas", null),
            new ActivityView(mona, StubCommentService.POSTED, ActivityKind.HomeRemoved, "Ideas", null, null),
            new ActivityView(mona, StubCommentService.POSTED, ActivityKind.HomeMoved, "Launch", "Review", null),
            new ActivityView(mona, StubCommentService.POSTED, ActivityKind.HomeMoved, "Launch", null, null),
        ]);

        IRenderedComponent<ActivityList> list = ShowActivity();

        Assert.Equal(expected, list.FindAll("#activity-list li .activity-text").Select(text => text.TextContent.Trim()));
        Assert.Equal(["Mona Al-Saud", "Size", "Large"], list.FindAll("#activity-list li .activity-text")[0].QuerySelectorAll("bdi").Select(name => name.TextContent));
    }

    [Fact]
    public void Activity_shows_the_names_people_typed_as_user_text_and_not_as_interface_words()
    {
        UseLanguage("en");

        IRenderedComponent<ActivityList> list = ShowActivity();

        string[][] typed = list.FindAll("#activity-list li .activity-text").Select(text => text.QuerySelectorAll("bdi").Select(name => name.TextContent).ToArray()).ToArray();
        Assert.Equal(
            [
                ["Mona Al-Saud", "Outline"],
                ["هدى الحربي", "Mona Al-Saud"],
                ["هدى الحربي", "Outline"],
                ["Mona Al-Saud"],
                ["Mona Al-Saud"],
                ["Mona Al-Saud", "Sketch", "Sketch the hero"],
                ["Mona Al-Saud"],
            ],
            typed);
    }

    [Fact]
    public void Activity_shows_each_time_relative_to_the_clock_with_the_absolute_time_on_hover()
    {
        UseLanguage("en");

        IRenderedComponent<ActivityList> list = ShowActivity();

        IElement oldest = list.FindAll("#activity-list li time")[^1];
        Assert.Equal("3 hours ago", oldest.TextContent);
        Assert.Equal("8 Dec 2026 12:00 PM", PlainSpaces(oldest.GetAttribute("title")));
    }

    private IRenderedComponent<CommentList> ShowComments() => Render<CommentList>(parameters => parameters
        .Add(component => component.TaskId, TASK)
        .Add(component => component.ProjectId, StubProjectService.LAUNCH));

    private IRenderedComponent<ActivityList> ShowActivity() => Render<ActivityList>(parameters => parameters.Add(component => component.TaskId, TASK));
}
