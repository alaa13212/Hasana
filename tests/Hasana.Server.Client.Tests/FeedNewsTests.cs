using Bunit;
using Hasana.Application.Activity;
using Hasana.Application.Comments;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Domain.Activity;
using Hasana.Domain.People;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>How a task's activity marks what came since the person saw it last.</summary>
public sealed class FeedNewsTests : LocalisedContextBase
{
    private const long TASK = DefaultServerAnswers.SETUP_TASK;

    private static readonly ActorSummary OTHER = new(70, "Mona Al-Saud", ActorKind.Person);
    private static readonly DateTimeOffset SEEN = DefaultServerAnswers.POSTED.AddDays(1);

    private readonly StubBrowserElements _elements = new();
    private readonly StubChangeFeed _feed = new();

    public FeedNewsTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Services.AddSingleton<IBrowserStorage>(new StubBrowserStorage());
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IChangeFeed>(_feed);
        Services.AddSingleton(TimeProvider.System);
        AnswerSeen(SEEN);
    }

    [Theory]
    [InlineData("en", "New", "2 new")]
    [InlineData("ar", "جديد", "2 جديد")]
    public async Task A_line_stands_before_the_first_new_comment_and_a_button_leads_there_until_it_is_in_sight(string code, string heading, string count)
    {
        UseLanguage(code);
        AnswerComments(Comment(1, -1), Comment(2, 1), Comment(3, 2));
        IRenderedComponent<TaskPane> pane = ShowPane();

        pane.WaitForAssertion(() => Assert.Equal(count, pane.Find("#task-feed-to-new").TextContent.Trim()));
        Assert.Equal(heading, pane.Find("#task-feed .list-heading").TextContent);
        Assert.NotNull(pane.Find($"#{TaskFeed.FIRST_NEW_ID} #comment-2"));
        Assert.Equal(TaskFeed.FIRST_NEW_ID, pane.Find("#task-feed .list-heading").NextElementSibling!.Id);
        AssertFitsAPhone(pane);

        await pane.Find("#task-feed-to-new").ClickAsync();
        Assert.Equal([TaskFeed.FIRST_NEW_ID], _elements.GoneTo);
        await pane.InvokeAsync(() => _elements.InSight.SetResult(true));

        pane.WaitForAssertion(() => Assert.Empty(pane.FindAll("#task-feed-to-new")));
        Assert.Single(pane.FindAll("#task-feed .list-heading"));
        pane.WaitForAssertion(() => Assert.Equal([null, SEEN.AddHours(2)], Noted()));
    }

    [Fact]
    public void New_entries_that_never_came_in_sight_are_not_noted_as_seen()
    {
        AnswerComments(Comment(1, 1));

        IRenderedComponent<TaskPane> pane = ShowPane();

        pane.WaitForAssertion(() => Assert.NotEmpty(pane.FindAll("#task-feed-to-new")));
        Assert.Equal([null], Noted());
    }

    [Fact]
    public void What_the_person_wrote_is_not_new_and_what_their_agent_wrote_is()
    {
        AnswerComments(Comment(1, 1) with { Author = OTHER with { Id = DefaultServerAnswers.ADMIN.Id } }, Comment(2, 2) with { Author = new ActorSummary(DefaultServerAnswers.ADMIN.Id, "Claude", ActorKind.Agent) });

        IRenderedComponent<TaskPane> pane = ShowPane();

        pane.WaitForAssertion(() => Assert.NotNull(pane.Find($"#{TaskFeed.FIRST_NEW_ID} #comment-2")));
        Assert.Equal("1 new", pane.Find("#task-feed-to-new").TextContent.Trim());
    }

    [Fact]
    public async Task A_first_visit_marks_nothing_but_what_comes_while_the_task_is_open()
    {
        AnswerSeen(null);
        AnswerComments(Comment(1, 1));
        IRenderedComponent<TaskPane> pane = ShowPane();
        pane.WaitForAssertion(() => Assert.Equal([null, SEEN.AddHours(1)], Noted()));
        Assert.Empty(pane.FindAll("#task-feed .list-heading"));

        AnswerComments(Comment(1, 1), Comment(2, 2));
        await pane.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Task, TASK)));

        pane.WaitForAssertion(() => Assert.NotNull(pane.Find($"#{TaskFeed.FIRST_NEW_ID} #comment-2")));
        Assert.Equal([null, SEEN.AddHours(1)], Noted());
    }

    [Fact]
    public void A_visit_that_cannot_be_noted_says_nothing()
    {
        Server.Refuse<ITaskVisitService>(service => service.VisitAsync(default!, default), Refusal.NoConnection);
        AnswerComments(Comment(1, 1));

        IRenderedComponent<TaskPane> pane = ShowPane();

        pane.WaitForAssertion(() => Assert.Single(Noted()));
        Assert.Empty(pane.FindAll("#task-feed .list-heading, #task-feed-section [role=alert]"));
    }

    [Theory]
    [InlineData("en", "45 new")]
    [InlineData("ar", "45 جديد")]
    public void More_than_a_page_of_new_changes_is_read_back_to_the_first_and_counted_whole(string code, string count)
    {
        UseLanguage(code);
        AnswerComments(Comment(100, -30));
        Server.AnswerActivity(Changes(70, newCount: 45));

        IRenderedComponent<TaskPane> pane = ShowPane();

        pane.WaitForAssertion(() => Assert.Equal(count, pane.Find("#task-feed-to-new").TextContent.Trim()));
        Assert.NotNull(pane.Find($"#{TaskFeed.FIRST_NEW_ID} #activity-26"));
        Assert.Equal(60, pane.FindAll("#task-feed .feed-change").Count);
        Assert.Single(pane.FindAll("#task-feed-earlier"));
        Assert.Equal([null], Noted());
    }

    [Fact]
    public async Task Another_part_of_the_feed_reads_back_to_its_own_first_new_change()
    {
        AnswerComments(Comment(100, -30));
        Server.AnswerActivity(Changes(70, newCount: 45).Select(change => change with { Kind = ActivityKind.Renamed, From = "Sketch", To = "Draft" }).ToList());
        IRenderedComponent<TaskPane> pane = ShowPane();
        pane.WaitForAssertion(() => Assert.Equal([null, SEEN.AddMinutes(45)], Noted()));
        Assert.Empty(pane.FindAll("#task-feed-to-new, #task-feed-earlier"));

        await pane.Find("#feed-mode-All").ChangeAsync("All");

        pane.WaitForAssertion(() => Assert.Equal("45 new", pane.Find("#task-feed-to-new").TextContent.Trim()));
        Assert.NotNull(pane.Find($"#{TaskFeed.FIRST_NEW_ID} #activity-26"));
    }

    [Fact]
    public void News_that_cannot_be_read_whole_is_not_noted_as_seen_and_earlier_changes_are_offered()
    {
        AnswerComments();
        ActorSummary me = OTHER with { Id = DefaultServerAnswers.ADMIN.Id };
        Server.AnswerActivity(Changes(70, newCount: 45).Select((change, index) => index < 20 ? change with { Actor = me } : change).ToList());
        Server.Refuse<ITaskActivityService, ActivityPage<ActivityView>>(service => service.GetActivityAsync(default!, default), Refusal.NoConnection);

        IRenderedComponent<TaskPane> pane = ShowPane();

        pane.WaitForAssertion(() => Assert.NotEmpty(Server.Sent<ITaskActivityService, TaskActivityQuery>(service => service.GetActivityAsync(default!, default))));
        pane.WaitForAssertion(() => Assert.Equal(20, pane.FindAll("#task-feed .feed-change").Count));
        Assert.Single(pane.FindAll("#task-feed-earlier"));
        Assert.Equal([null], Noted());
        Assert.Empty(pane.FindAll("#task-feed-section [role=alert]"));
    }

    /// <summary>A history of <paramref name="count" /> changes a minute apart, newest first and with the highest id, the last <paramref name="newCount" /> made since the task was seen.</summary>
    private static List<ActivityView> Changes(int count, int newCount) => Enumerable.Range(0, count)
        .Select(index => new ActivityView(OTHER, SEEN.AddMinutes(newCount - index), ActivityKind.TaskRestored, null, null, null) { Id = count - index }).ToList();

    private static CommentView Comment(long id, int hoursAfterSeen) => new(id, OTHER, "<p>Good</p>", SEEN.AddHours(hoursAfterSeen), IsDeleted: false, IsOwn: false);

    private void AnswerComments(params CommentView[] comments) => Server.Answer<ICommentService, IReadOnlyList<CommentView>>(service => service.GetCommentsAsync(0, default), comments);

    private void AnswerSeen(DateTimeOffset? seenUntil) => Server.Answer<ITaskVisitService, TaskVisitView>(service => service.VisitAsync(default!, default), new TaskVisitView(seenUntil));

    private IReadOnlyList<DateTimeOffset?> Noted() => Server.Sent<ITaskVisitService, TaskVisitForm>(service => service.VisitAsync(default!, default)).Select(form => form.SeenUntil).ToList();

    private IRenderedComponent<TaskPane> ShowPane() => RenderSignedIn<TaskPane>(DefaultServerAnswers.ADMIN, parameters => parameters.Add(pane => pane.TaskId, TASK));
}
