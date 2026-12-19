using Bunit;
using Hasana.Application.MyWork;
using Hasana.Application.Projects;
using Hasana.Application.Reviews;
using Hasana.Application.Sections;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class BlockedStatusScreenTests : LocalisedContextBase
{
    private const long ME = 1;

    private static readonly TaskDependencies WAITING = new([new DependencyView(7, "Sketch the hero", DependencyType.FinishToStart, true, true)], [], 2);

    public BlockedStatusScreenTests()
    {
        ComponentFactories.AddStub<ProjectFields>();
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Services.AddSingleton(TimeProvider.System);
    }

    [Theory]
    [InlineData(WorkStatus.InProgress, true)]
    [InlineData(WorkStatus.Done, true)]
    [InlineData(WorkStatus.Rejected, false)]
    [InlineData(WorkStatus.Approved, false)]
    [InlineData(WorkStatus.ToDo, false)]
    [InlineData(WorkStatus.InReview, false)]
    public void Only_starting_or_completing_a_waiting_task_asks_first(WorkStatus status, bool isAsked)
    {
        UseLanguage("en");
        List<StatusRequest> approved = [];
        IRenderedComponent<StatusGuard> guard = Render<StatusGuard>(parameters => parameters
            .Add(component => component.OnApproved, EventCallback.Factory.Create<StatusRequest>(this, approved.Add)));

        guard.InvokeAsync(() => guard.Instance.RequestAsync(new StatusRequest(5, "Ink it", status, 2)));

        Assert.Equal(isAsked, guard.FindAll("#task-status-warning").Count == 1);
        Assert.Equal(isAsked ? 0 : 1, approved.Count);
    }

    [Fact]
    public void A_task_waiting_on_nothing_open_is_never_asked_about()
    {
        UseLanguage("en");
        List<StatusRequest> approved = [];
        IRenderedComponent<StatusGuard> guard = Render<StatusGuard>(parameters => parameters
            .Add(component => component.OnApproved, EventCallback.Factory.Create<StatusRequest>(this, approved.Add)));

        guard.InvokeAsync(() => guard.Instance.RequestAsync(new StatusRequest(5, "Ink it", WorkStatus.Done, 0)));

        Assert.Empty(guard.FindAll("#task-status-warning"));
        Assert.Single(approved);
    }

    [Theory]
    [InlineData("en", "Complete anyway", "This task still waits on open blocking tasks (2).")]
    [InlineData("ar", "أكمل على أي حال", "ما زالت هذه المهمة تنتظر مهام معترضة مفتوحة (2).")]
    public void A_list_row_asks_before_completing_a_task_that_waits_and_goes_on_when_confirmed(string code, string anyway, string words)
    {
        UseLanguage(code);
        AnswerProject(new TaskRow(21, "Set up the rig", WorkStatus.InProgress, 0, OpenBlockingCount: 2));
        IRenderedComponent<ProjectPage> page = Render<ProjectPage>(parameters => parameters.Add(project => project.ProjectId, DefaultServerAnswers.LAUNCH));

        page.Find("#task-21 .check-circle").Click();

        Assert.Contains(words, page.Find("#task-status-warning span").TextContent);
        Assert.Contains("Set up the rig", page.Find("#task-status-warning span").TextContent);
        Assert.Empty(Server.CallsTo<ITaskService>(service => service.SetStatusAsync(default!, default)));
        Assert.Equal(anyway, page.Find("#status-anyway").TextContent.Trim());
        AssertFitsAPhone(page);

        page.Find("#status-anyway").Click();

        page.WaitForAssertion(() =>
        {
            TaskStatusForm sent = Assert.Single(Server.Sent<ITaskService, TaskStatusForm>(service => service.SetStatusAsync(default!, default)));
            Assert.Equal((21L, WorkStatus.Done), (sent.TaskId, sent.Status));
        });
    }

    [Fact]
    public void Cancelling_the_warning_changes_nothing_and_rejecting_a_waiting_task_asks_nothing()
    {
        UseLanguage("en");
        AnswerProject(new TaskRow(21, "Set up the rig", WorkStatus.InReview, 0, OpenBlockingCount: 1));
        IRenderedComponent<ProjectPage> page = Render<ProjectPage>(parameters => parameters.Add(project => project.ProjectId, DefaultServerAnswers.LAUNCH));
        page.Find("#task-21 .check-circle").Click();

        page.Find("#status-21-InProgress").Click();
        page.Find("#status-cancel").Click();

        Assert.Empty(page.FindAll("#task-status-warning"));
        Assert.Empty(Server.CallsTo<ITaskService>(service => service.SetStatusAsync(default!, default)));

        page.Find("#task-21 .check-circle").Click();
        page.Find("#status-21-Rejected").Click();

        Assert.Empty(page.FindAll("#task-status-warning"));
        TaskStatusForm sent = Assert.Single(Server.Sent<ITaskService, TaskStatusForm>(service => service.SetStatusAsync(default!, default)));
        Assert.Equal((21L, WorkStatus.Rejected), (sent.TaskId, sent.Status));
    }

    [Fact]
    public void A_board_card_asks_before_completing_a_task_that_waits()
    {
        UseLanguage("en");
        AnswerProject(new TaskRow(21, "Set up the rig", WorkStatus.InProgress, 0, OpenBlockingCount: 1));
        Services.GetRequiredService<NavigationManager>().NavigateTo(ProjectLink.BoardPathOf(DefaultServerAnswers.LAUNCH));
        IRenderedComponent<ProjectPage> page = Render<ProjectPage>(parameters => parameters.Add(project => project.ProjectId, DefaultServerAnswers.LAUNCH));

        page.Find("#board-task-21 .check-circle").Click();

        Assert.Single(page.FindAll("#task-status-warning"));
        Assert.Empty(Server.CallsTo<ITaskService>(service => service.SetStatusAsync(default!, default)));
        page.Find("#status-anyway").Click();
        page.WaitForAssertion(() => Assert.Single(Server.CallsTo<ITaskService>(service => service.SetStatusAsync(default!, default))));
    }

    [Fact]
    public void A_subtask_row_asks_before_completing_a_subtask_that_waits()
    {
        UseLanguage("en");
        TaskDetail detail = DefaultServerAnswers.SETUP_TASK_DETAIL with { SubtaskSections = [new SectionView(null, null, [new TaskRow(42, "Skin weights", WorkStatus.ToDo, 0, OpenBlockingCount: 1)])] };
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), detail);
        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(component => component.TaskId, detail.Id));

        pane.Find("#subtask-check-42").Click();

        Assert.Single(pane.FindAll("#task-status-warning"));
        Assert.Empty(Server.CallsTo<ITaskService>(service => service.SetStatusAsync(default!, default)));
        pane.Find("#status-anyway").Click();
        pane.WaitForAssertion(() =>
        {
            TaskStatusForm sent = Assert.Single(Server.Sent<ITaskService, TaskStatusForm>(service => service.SetStatusAsync(default!, default)));
            Assert.Equal((42L, WorkStatus.Done), (sent.TaskId, sent.Status));
        });
    }

    [Fact]
    public void A_my_tasks_row_asks_before_starting_or_completing_a_task_that_waits()
    {
        UseLanguage("en");
        Server.Answer<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default),
            new MyTasks([new MyTaskRow(new TaskRow(11, "Rig the cape", WorkStatus.InProgress, 0, OpenBlockingCount: 1), null, true)], [], []));

        IRenderedComponent<MyTasksPage> page = ShowMyTasks();
        page.Find("#my-task-11 .check-circle").Click();

        Assert.Single(page.FindAll("#task-status-warning"));
        Assert.Empty(Server.CallsTo<ITaskService>(service => service.SetStatusAsync(default!, default)));
        page.Find("#status-anyway").Click();
        page.WaitForAssertion(() => Assert.Single(Server.CallsTo<ITaskService>(service => service.SetStatusAsync(default!, default))));
    }

    [Fact]
    public void Reworking_rejected_work_on_a_task_that_waits_asks_first_and_closing_it_as_rejected_does_not()
    {
        UseLanguage("en");
        TaskDetail detail = DefaultServerAnswers.SETUP_TASK_DETAIL with { Status = WorkStatus.ReviewRejected, Review = RejectedReview(), Dependencies = WAITING };
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), detail);
        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(component => component.TaskId, detail.Id));

        pane.Find("#rework-rejected").Click();

        Assert.Equal("Start anyway", pane.Find("#status-anyway").TextContent.Trim());
        Assert.Empty(Server.CallsTo<ITaskService>(service => service.SetStatusAsync(default!, default)));
        pane.Find("#status-cancel").Click();

        pane.Find("#close-rejected").Click();

        Assert.Empty(pane.FindAll("#task-status-warning"));
        TaskStatusForm sent = Assert.Single(Server.Sent<ITaskService, TaskStatusForm>(service => service.SetStatusAsync(default!, default)));
        Assert.Equal(WorkStatus.Rejected, sent.Status);
    }

    private static WorkReviewView RejectedReview()
    {
        DeliverableView deliverable = new(5, string.Empty, false, ApprovalRule.All, ReviewOutcome.Rejected, false, 0, 1,
            [new ReviewerView(DefaultServerAnswers.SARA)], [], [new ReviewRoundView(1, DefaultServerAnswers.OMAR, new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero), [])]);
        return new WorkReviewView(ReviewOutcome.Rejected, false, [deliverable]);
    }

    private void AnswerProject(TaskRow task) =>
        Server.Answer<IProjectService, ProjectDetail>(service => service.GetProjectAsync(default!, default),
            DefaultServerAnswers.LAUNCH_DETAIL with { Sections = [new SectionView(null, null, [task])] });

    private IRenderedComponent<MyTasksPage> ShowMyTasks()
    {
        RenderFragment content = builder =>
        {
            builder.OpenComponent<MyTasksPage>(0);
            builder.CloseComponent();
        };

        return Render<CascadingValue<SignedInPerson>>(parameters => parameters
            .Add(value => value.Value, new SignedInPerson(ME, "Huda", false))
            .Add(value => value.ChildContent, content)).FindComponent<MyTasksPage>();
    }
}
