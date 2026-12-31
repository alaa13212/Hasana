using Bunit;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.RemoteService;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Tests;

/// <summary>What completing one task asks while its Expected deliverables are missing.</summary>
public sealed class ExpectedCompletionScreenTests : StatusWarningTestsBase
{
    private const long TASK = 21;

    private static readonly ExpectedDeliverableName PULL_REQUEST = new(null, DeliverableCarries.PullRequest);
    private static readonly ExpectedDeliverableName SHOP = new("Tell the shop team", null);

    public static TheoryData<Exception> FAILURES => [new RefusedException(Refusal.NoConnection), new RemoteServiceException("The server failed.", 500), new HttpRequestException("Away")];

    private readonly List<StatusRequest> _approved = [];

    [Theory]
    [InlineData("en", "Set up the rig 2 expected deliverables are missing: GitHub pull request and Tell the shop team.", "Complete anyway")]
    [InlineData("ar", null, "أكمل على أي حال")]
    public async Task The_task_pane_names_what_is_missing_and_completes_only_when_confirmed(string code, string? words, string anyway)
    {
        UseLanguage(code);
        ExpectedDeliverablesView expected = new(
        [
            new ExpectedDeliverableView(11, string.Empty, string.Empty, new DeliverableKindSummary(4, string.Empty, DeliverableCarries.PullRequest, DeliverableIcon.File), null),
            new ExpectedDeliverableView(12, "Tell the shop team", string.Empty, null, null) { State = ExpectedState.InReview },
            new ExpectedDeliverableView(13, "Copy", string.Empty, null, null) { State = ExpectedState.Delivered },
            new ExpectedDeliverableView(14, "Icons", string.Empty, null, null) { State = ExpectedState.NotNeeded },
        ], CanAdd: true);
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), DefaultServerAnswers.SETUP_TASK_DETAIL with { Expected = expected });
        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(component => component.TaskId, DefaultServerAnswers.SETUP_TASK_DETAIL.Id));

        await pane.Find("#pane-complete").ClickAsync();
        string asked = Words(pane);
        if (words is not null)
            Assert.Equal(words, asked);
        Assert.Contains("Tell the shop team", asked);
        Assert.DoesNotContain("Copy", asked);
        Assert.DoesNotContain("Icons", asked);
        Assert.Equal(anyway, pane.Find("#status-anyway").TextContent.Trim());
        AssertFitsAPhone(pane);
        await pane.Find("#status-cancel").ClickAsync();
        Assert.Empty(pane.FindAll("#task-status-warning"));
        Assert.Empty(Sent());

        await pane.Find("#pane-complete").ClickAsync();
        await pane.Find("#status-anyway").ClickAsync();
        await pane.WaitForAssertionAsync(() => Assert.Equal(WorkStatus.Done, Assert.Single(Sent()).Status));
    }

    [Theory]
    [InlineData("en", "2 expected deliverables are missing.", "2 expected deliverables are missing: GitHub pull request and Tell the shop team.")]
    [InlineData("ar", null, null)]
    public async Task A_row_asks_at_once_and_names_what_is_missing_when_it_is_read(string code, string? unnamed, string? named)
    {
        UseLanguage(code);
        TaskCompletionSource<IReadOnlyList<ExpectedDeliverableName>> reading = Hold();
        TaskRow row = new(TASK, "Set up the rig", WorkStatus.InProgress, 0) { Expected = new ExpectedProgress(1, 3) };
        Server.Answer<IProjectService, ProjectDetail>(service => service.GetProjectAsync(default!, default),
            DefaultServerAnswers.LAUNCH_DETAIL with { Sections = [new SectionView(null, null, [row])] });
        IRenderedComponent<ProjectPage> page = Render<ProjectPage>(parameters => parameters.Add(project => project.ProjectId, DefaultServerAnswers.LAUNCH));

        Task asking = page.Find("#task-21 .check-circle").ClickAsync();
        string before = Words(page);
        Assert.DoesNotContain("Tell the shop team", before);
        reading.SetResult([PULL_REQUEST, SHOP]);
        await asking;

        await page.WaitForAssertionAsync(() => Assert.Contains("Tell the shop team", Words(page)));
        if (unnamed is not null && named is not null)
        {
            Assert.EndsWith(unnamed, before);
            Assert.EndsWith(named, Words(page));
        }

        AssertFitsAPhone(page);
        Assert.Empty(Sent());
        await page.Find("#status-anyway").ClickAsync();
        await page.WaitForAssertionAsync(() => Assert.Equal((TASK, WorkStatus.Done), (Assert.Single(Sent()).TaskId, Sent()[0].Status)));
    }

    [Theory]
    [InlineData(WorkStatus.Done, true)]
    [InlineData(WorkStatus.InProgress, false)]
    [InlineData(WorkStatus.Rejected, false)]
    [InlineData(WorkStatus.ToDo, false)]
    public async Task Only_completing_asks_about_what_is_missing(WorkStatus status, bool isAsked)
    {
        UseLanguage("en");
        IRenderedComponent<StatusGuard> guard = ShowGuard();

        await RequestAsync(guard, Request(status) with { MissingNames = [SHOP], MissingCount = 1 });

        Assert.Equal((isAsked ? 1 : 0, isAsked ? 0 : 1), (guard.FindAll("#task-status-warning").Count, _approved.Count));
    }

    [Fact]
    public async Task A_task_that_waits_on_others_and_misses_items_is_asked_about_once()
    {
        UseLanguage("en");
        IRenderedComponent<StatusGuard> guard = ShowGuard();

        await RequestAsync(guard, Request(WorkStatus.Done) with { OpenBlockingCount = 2, MissingNames = [SHOP], MissingCount = 1 });

        Assert.Equal("Ink it This task still waits on open blocking tasks (2). 1 expected deliverable is missing: Tell the shop team.", Words(guard));
        Assert.Single(guard.FindAll("#status-anyway"));
    }

    [Fact]
    public async Task A_task_nothing_is_missing_from_any_more_completes_without_an_answer()
    {
        UseLanguage("en");
        Server.Answer<IExpectedDeliverableService, IReadOnlyList<ExpectedDeliverableName>>(service => service.GetMissingAsync(0, default), []);
        IRenderedComponent<StatusGuard> guard = ShowGuard();

        await RequestAsync(guard, Request(WorkStatus.Done));

        Assert.Empty(guard.FindAll("#task-status-warning"));
        Assert.Single(_approved);
    }

    [Theory]
    [MemberData(nameof(FAILURES))]
    public async Task The_question_stands_without_names_that_cannot_be_read(Exception failure)
    {
        UseLanguage("en");
        Server.Fault<IExpectedDeliverableService, IReadOnlyList<ExpectedDeliverableName>>(service => service.GetMissingAsync(0, default), failure);
        IRenderedComponent<StatusGuard> guard = ShowGuard();

        await RequestAsync(guard, Request(WorkStatus.Done));

        Assert.Equal("Ink it 2 expected deliverables are missing.", Words(guard));
        await guard.Find("#status-anyway").ClickAsync();
        Assert.Single(_approved);
    }

    [Theory]
    [InlineData("#status-cancel", 0)]
    [InlineData("#status-anyway", 1)]
    public async Task Names_read_after_the_answer_change_nothing(string answer, int approvals)
    {
        UseLanguage("en");
        TaskCompletionSource<IReadOnlyList<ExpectedDeliverableName>> reading = Hold();
        IRenderedComponent<StatusGuard> guard = ShowGuard();
        Task asking = RequestAsync(guard, Request(WorkStatus.Done));

        await guard.Find(answer).ClickAsync();
        reading.SetResult([]);
        await asking;

        Assert.Empty(guard.FindAll("#task-status-warning"));
        Assert.Equal(approvals, _approved.Count);
    }

    [Fact]
    public async Task Leaving_while_the_names_are_read_completes_nothing()
    {
        UseLanguage("en");
        TaskCompletionSource<IReadOnlyList<ExpectedDeliverableName>> reading = Hold();
        IRenderedComponent<StatusGuard> guard = ShowGuard();
        Task asking = RequestAsync(guard, Request(WorkStatus.Done));

        await DisposeComponentsAsync();
        reading.SetResult([]);
        await asking;

        Assert.Empty(_approved);
    }

    private static StatusRequest Request(WorkStatus status) => new(5, "Ink it", status, 0) { MissingCount = 2 };

    private static Task RequestAsync(IRenderedComponent<StatusGuard> guard, StatusRequest request) => guard.InvokeAsync(() => guard.Instance.RequestAsync(request));

    /// <summary>What the question says, on one line and without the marks that keep a typed name's direction to itself.</summary>
    private static string Words(IRenderedComponent<IComponent> page) => string.Join(' ',
        page.Find("#task-status-warning span").TextContent.Replace("\u2068", string.Empty).Replace("\u2069", string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private TaskCompletionSource<IReadOnlyList<ExpectedDeliverableName>> Hold() =>
        Server.Hold<IExpectedDeliverableService, IReadOnlyList<ExpectedDeliverableName>>(service => service.GetMissingAsync(0, default));

    private IReadOnlyList<TaskStatusForm> Sent() => Server.Sent<ITaskService, TaskStatusForm>(service => service.SetStatusAsync(default!, default));

    private IRenderedComponent<StatusGuard> ShowGuard() =>
        Render<StatusGuard>(parameters => parameters.Add(component => component.OnApproved, EventCallback.Factory.Create<StatusRequest>(this, _approved.Add)));
}
