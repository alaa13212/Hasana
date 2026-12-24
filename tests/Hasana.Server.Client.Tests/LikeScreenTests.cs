using AngleSharp.Dom;
using Bunit;
using Hasana.Application.Comments;
using Hasana.Application.Likes;
using Hasana.Application.LiveUpdates;
using Hasana.Application.MyWork;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Sections;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Domain.Likes;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class LikeScreenTests : LocalisedContextBase
{
    private const long TASK = DefaultServerAnswers.SETUP_TASK;

    private static readonly LikesView BY_SARA_AND_HUDA = new(["Huda", "سارة"], IsLiked: false);

    private static readonly CommentView COMMENT = new(1, new PersonSummary(10, "Huda", "huda@alnoor.example").AsActor(), "<p>Good</p>", DefaultServerAnswers.POSTED, false, false);

    private static readonly StatusUpdateView UPDATE =
        new(new StatusUpdateSummary(31, StatusUpdateValue.OnTrack, "Week one", null, DefaultServerAnswers.POSTED, false), DefaultServerAnswers.LAUNCH, false, "", "<p>Rigged</p>", "", "", null) { Likes = BY_SARA_AND_HUDA };

    private readonly StubChangeFeed _feed = new();

    public LikeScreenTests()
    {
        ComponentFactories.AddStub<ProjectFields>();
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Services.AddSingleton<IBrowserStorage>(new StubBrowserStorage());
        Services.AddSingleton<IChangeFeed>(_feed);
        Services.AddSingleton(TimeProvider.System);
    }

    [Theory]
    [InlineData("en", "Like \u2068Set up the rig\u2069", "Like", "Liked by Huda, سارة")]
    [InlineData("ar", "أعجبني: \u2068Set up the rig\u2069", "أعجبني", "نال إعجاب Huda، سارة")]
    public async Task The_pane_takes_a_tasks_first_like_and_names_those_who_like_it(string code, string label, string hint, string names)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = WaitUntilEditable(Render<TaskPane>(parameters => parameters.Add(shown => shown.TaskId, TASK)));
        Assert.Equal((label, "false", string.Empty), Shown(pane.Find("#like-task")));
        Assert.Equal(hint, pane.Find("#like-task-names").TextContent.Trim());

        AnswerPane(new LikesView(BY_SARA_AND_HUDA.Names, IsLiked: true));
        pane.Find("#like-task").Click();

        Assert.Equal([(LikedKind.Task, TASK, true)], Sent());
        Assert.Equal((label, "true", "2"), Shown(pane.Find("#like-task")));
        Assert.Equal(names, string.Join(' ', pane.Find("#like-task-names").TextContent.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Replace(" ,", ",").Replace(" ،", "،"));
        Assert.Equal("like-task-names", pane.Find("#like-task").GetAttribute("aria-describedby"));
        AssertFitsAPhone(pane);

        AnswerPane(new LikesView(["Huda"], IsLiked: true));
        await pane.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Task, TASK)));
        Assert.Equal("1", pane.Find("#like-task .like-count").TextContent);

        pane.Find("#like-task").Click();
        Assert.Equal((LikedKind.Task, TASK, false), Sent()[^1]);
    }

    [Fact]
    public void A_second_click_waits_for_the_first_like_and_a_refusal_shows_beside_the_button()
    {
        UseLanguage("en");
        TaskCompletionSource<object?> held = Server.Hold<ILikeService>(service => service.SetLikeAsync(default!, default));
        IRenderedComponent<LikeButton> button = Render<LikeButton>(parameters => parameters
            .Add(shown => shown.Id, "like").Add(shown => shown.Kind, LikedKind.Comment).Add(shown => shown.ItemId, 7).Add(shown => shown.Label, "Like it"));

        button.Find("button").Click();
        button.Find("button").Click();

        Assert.Single(Sent());
        held.SetException(new RefusedException(Refusal.UnknownTask));
        button.WaitForAssertion(() => Assert.NotEmpty(button.FindAll("[role=alert]")));
        button.Find("button").Click();
        Assert.Equal(2, Sent().Count);
    }

    [Theory]
    [InlineData("en", "Like the comment by \u2068Huda\u2069, ")]
    [InlineData("ar", "أعجبني تعليق \u2068Huda\u2069، ")]
    public void Each_comment_on_a_task_has_its_own_like_and_a_deleted_one_has_none(string code, string label)
    {
        UseLanguage(code);
        Server.Answer<ICommentService, IReadOnlyList<CommentView>>(service => service.GetCommentsAsync(0, default),
            [COMMENT with { Likes = LikesView.NONE }, COMMENT with { Id = 2, Likes = BY_SARA_AND_HUDA }, COMMENT with { Id = 3, IsDeleted = true }]);
        IRenderedComponent<TaskFeed> feed = Render<TaskFeed>(parameters => parameters.Add(shown => shown.TaskId, TASK));

        Assert.Equal(["like-comment-1", "like-comment-2"], feed.FindAll(".like-button").Select(button => button.Id));
        Assert.StartsWith(label, feed.Find("#like-comment-1").GetAttribute("aria-label"));
        Assert.Equal("2", feed.Find("#like-comment-2 .like-count").TextContent);

        LikeButton first = feed.FindComponents<LikeButton>()[0].Instance;
        Server.Answer<ICommentService, IReadOnlyList<CommentView>>(service => service.GetCommentsAsync(0, default), [COMMENT with { Likes = BY_SARA_AND_HUDA }]);
        feed.Find("#like-comment-1").Click();

        Assert.Equal([(LikedKind.Comment, 1L, true)], Sent());
        Assert.Equal(2, Server.CallsTo<ICommentService>(service => service.GetCommentsAsync(0, default)).Count);
        Assert.Same(first, Assert.Single(feed.FindComponents<LikeButton>()).Instance);
    }

    [Theory]
    [InlineData("en", "Like the Status update \u2068Week one\u2069")]
    [InlineData("ar", "أعجبني تحديث الحالة \u2068Week one\u2069")]
    public void A_Status_update_has_a_like_and_its_comments_have_none(string code, string label)
    {
        UseLanguage(code);
        bool isReadAgain = false;
        IRenderedComponent<StatusUpdateArticle> article = Render<StatusUpdateArticle>(parameters => parameters
            .Add(shown => shown.View, UPDATE)
            .Add(shown => shown.Comments, [COMMENT])
            .Add(shown => shown.OnChanged, () => isReadAgain = true));

        Assert.Equal((label, "false", "2"), Shown(Assert.Single(article.FindAll(".like-button"))));

        article.Find("#like-status-update-31").Click();

        Assert.Equal([(LikedKind.StatusUpdate, 31L, true)], Sent());
        Assert.True(isReadAgain);
        AssertFitsAPhone(article);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_row_of_the_list_shows_likes_from_the_first_one_and_gives_or_takes_ones_own_without_opening_the_task(string code)
    {
        UseLanguage(code);
        AnswerProject(BY_SARA_AND_HUDA);
        IRenderedComponent<ProjectPage> page = ShowProject(ProjectLink.PathOf(DefaultServerAnswers.LAUNCH));

        Assert.Equal("task-like-21", Assert.Single(page.FindAll(".like-button")).Id);
        AnswerProject(new LikesView(["Huda", "Mona", "سارة"], IsLiked: true));
        page.Find("#task-like-21").Click();

        Assert.Equal([(LikedKind.Task, TASK, true)], Sent());
        Assert.Equal(("true", "3"), (page.Find("#task-like-21").GetAttribute("aria-pressed"), page.Find("#task-like-21 .like-count").TextContent));
        Assert.Empty(page.FindAll("#task-pane"));
        AssertFitsAPhone(page);

        AnswerProject(LikesView.NONE);
        page.Find("#task-like-21").Click();
        Assert.False(Sent()[^1].IsLiked);
        Assert.Empty(page.FindAll(".like-button"));
    }

    [Fact]
    public void A_subtask_row_shows_its_likes_and_takes_one()
    {
        UseLanguage("en");
        AnswerSubtask(BY_SARA_AND_HUDA);
        IRenderedComponent<ProjectPage> page = ShowProject(ProjectLink.PathOf(DefaultServerAnswers.LAUNCH));
        page.Find("#task-expand-21").Click();
        Assert.Equal("2", page.Find("#task-21-subtasks #task-like-41 .like-count").TextContent);

        AnswerSubtask(new LikesView(["Huda", "Mona", "سارة"], IsLiked: true));
        page.Find("#task-like-41").Click();

        Assert.Equal([(LikedKind.Task, 41L, true)], Sent());
        page.WaitForAssertion(() => Assert.Equal("3", page.Find("#task-like-41 .like-count").TextContent));
        Assert.Empty(page.FindAll("#task-pane"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_board_card_shows_likes_from_the_first_one_and_takes_ones_own(string code)
    {
        UseLanguage(code);
        AnswerProject(BY_SARA_AND_HUDA);
        IRenderedComponent<ProjectPage> page = ShowProject(ProjectLink.BoardPathOf(DefaultServerAnswers.LAUNCH));

        Assert.Equal("board-task-like-21", Assert.Single(page.FindAll(".like-button")).Id);
        AnswerProject(new LikesView(["Huda", "Mona", "سارة"], IsLiked: true));
        page.Find("#board-task-like-21").Click();

        Assert.Equal([(LikedKind.Task, TASK, true)], Sent());
        Assert.Equal("3", page.Find("#board-task-like-21 .like-count").TextContent);
        Assert.Empty(page.FindAll("#task-pane"));
    }

    [Theory]
    [InlineData("/my-tasks")]
    [InlineData("/my-tasks?view=board")]
    public void My_Tasks_shows_no_likes(string address)
    {
        UseLanguage("en");
        TaskRow liked = new(TASK, "Set up the rig", WorkStatus.ToDo, 0) { Likes = BY_SARA_AND_HUDA };
        Server.Answer<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default), MyTaskLists.Of(new MyTaskRow(liked, null, true)));
        Services.GetRequiredService<NavigationManager>().NavigateTo(address);

        IRenderedComponent<MyTasksPage> page = RenderSignedIn<MyTasksPage>(new SignedInPerson(1, "Huda", IsWorkspaceAdmin: false, HasLetterShortcuts: true));

        Assert.Contains("Set up the rig", page.Markup);
        Assert.Empty(page.FindAll(".like-button"));
    }

    /// <summary>What a like button says: its accessible name, whether it is pressed, and its count.</summary>
    private static (string? Label, string? IsPressed, string Count) Shown(IElement button) =>
        (button.GetAttribute("aria-label"), button.GetAttribute("aria-pressed"), button.TextContent.Trim());

    private IReadOnlyList<(LikedKind Kind, long ItemId, bool IsLiked)> Sent() =>
        Server.Sent<ILikeService, LikeForm>(service => service.SetLikeAsync(default!, default)).Select(form => (form.Kind, form.ItemId, form.IsLiked)).ToList();

    private void AnswerPane(LikesView likes) =>
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), DefaultServerAnswers.SETUP_TASK_DETAIL with { Likes = likes });

    private void AnswerSubtask(LikesView likes) =>
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with { SubtaskSections = [new SectionView(null, null, [new TaskRow(41, "Skeleton", WorkStatus.ToDo, 0) { Likes = likes }])] });

    private void AnswerProject(LikesView likes) =>
        Server.Answer<IProjectService, ProjectDetail>(service => service.GetProjectAsync(default!, default), DefaultServerAnswers.LAUNCH_DETAIL with
        {
            Sections = [new SectionView(null, null, [new TaskRow(TASK, "Set up the rig", WorkStatus.InProgress, 2) { Likes = likes }, new TaskRow(22, "Review shots", WorkStatus.ToDo, 0)])],
        });

    private IRenderedComponent<ProjectPage> ShowProject(string address)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(address);
        return Render<ProjectPage>(parameters => parameters.Add(project => project.ProjectId, DefaultServerAnswers.LAUNCH));
    }
}
