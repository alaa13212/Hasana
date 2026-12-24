using Bunit;
using Hasana.Application.Decisions;
using Hasana.Application.Intake;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Application.Sections;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>When the sections of the Task pane, the project page and the task lists ask the server for their data.</summary>
public sealed class SectionReadTests : LocalisedContextBase
{
    private const long DELIVERABLE = 5;
    private const long DECISION = 7;

    /// <summary>Every read the sections make for <see cref="BUSY_TASK" />, one entry for each time it is asked.</summary>
    private static readonly string[] SECTION_READS =
    [
        "DecisionRequestService/GetRouteCandidates",
        "IntakeService/GetOriginals",
        "ProjectService/GetActiveProjects",
        "RecordedDecisionService/GetForTask",
        "ReviewService/GetHandCandidates",
        "ReviewService/GetRequestOptions",
        "ReviewService/GetRequestOptions",
        "ReviewService/GetRouteCandidates",
        "TagService/GetTaskTagChoices",
        "TaskService/GetAssignable",
        "TaskService/GetAssignable",
    ];

    /// <summary>A task that waits for triage, a review and a decision at once, all of which the person may route and change.</summary>
    private static readonly TaskDetail BUSY_TASK = DefaultServerAnswers.SETUP_TASK_DETAIL with
    {
        Triage = new TriageRights(CanTriage: true, CanClaim: true),
        Review = new WorkReviewView(ReviewOutcome.Pending, false,
        [
            new DeliverableView(DELIVERABLE, string.Empty, false, ApprovalRule.All, ReviewOutcome.Pending, false, 0, 1, [new ReviewerView(DefaultServerAnswers.OMAR)], [DefaultServerAnswers.OMAR],
                [new ReviewRoundView(1, DefaultServerAnswers.SARA, DefaultServerAnswers.POSTED, [])], CanHand: true, CanRoute: true),
        ], CanChange: true),
        DecisionRequests =
        [
            new DecisionRequestView(DECISION, 1, false, true, true, false,
            [
                new DecisionRoundView(1, DefaultServerAnswers.SARA, null, "Which vendor?", string.Empty, new(new DateOnly(2026, 12, 10), 2), [], DefaultServerAnswers.POSTED,
                    Team: new TeamSummary(3, "Design", null, TeamRights.NONE)),
            ], CanChange: true, CanWithdraw: true, CanRoute: true),
        ],
    };

    private readonly StubChangeFeed _changes = new();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero));

    public SectionReadTests()
    {
        UseLanguage("en");
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IChangeFeed>(_changes);
        Services.AddSingleton<TimeProvider>(_clock);
        Server.Answer<IReviewService, IReadOnlyList<PersonSummary>>(service => service.GetRouteCandidatesAsync(0, 0, default), [DefaultServerAnswers.OMAR]);
        Server.Answer<IReviewService, IReadOnlyList<PersonSummary>>(service => service.GetHandCandidatesAsync(0, 0, default), [DefaultServerAnswers.OMAR]);
        Server.Answer<IDecisionRequestService, IReadOnlyList<PersonSummary>>(service => service.GetRouteCandidatesAsync(0, 0, default), [DefaultServerAnswers.OMAR]);
        Server.Answer<ITaskService, IReadOnlyList<PersonSummary>>(service => service.GetAssignableAsync(0, default), [DefaultServerAnswers.OMAR, DefaultServerAnswers.SARA]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Typing_in_the_description_asks_the_server_nothing(bool isBusy)
    {
        if (isBusy)
            AnswerTask(BUSY_TASK);

        IRenderedComponent<TaskPane> pane = ShowPane();
        pane.EditDescription();
        Server.ClearCalls();

        foreach (string typed in new[] { "R", "Ri", "Rig", "Rig it" })
            pane.Find("#task-description").Input(typed);

        Assert.Empty(Server.Routes);
    }

    [Fact]
    public async Task Each_section_reads_once_as_the_pane_opens_and_once_for_each_fresh_read_of_the_task()
    {
        AnswerTask(BUSY_TASK);

        IRenderedComponent<TaskPane> pane = ShowPane();
        Assert.Equal(SECTION_READS, SectionReads());

        Server.ClearCalls();
        await ChangeElsewhereAsync(pane);
        Assert.Equal(SECTION_READS, SectionReads());
    }

    [Fact]
    public async Task A_change_made_in_a_section_reads_each_section_once()
    {
        AnswerTask(BUSY_TASK);
        Server.Answer<ITagService>(service => service.RemoveTagAsync(default!, default));
        Server.Answer<IDecisionRequestService>(service => service.WithdrawAsync(default!, default));
        IRenderedComponent<TaskPane> pane = ShowPane();

        foreach (string change in new[] { "#remove-tag-1", $"#withdraw-decision-{DECISION}", "#claim-task" })
        {
            Server.ClearCalls();
            await pane.Find(change).ClickAsync();
            Assert.Equal(SECTION_READS, SectionReads());
        }
    }

    [Fact]
    public void A_refused_read_of_options_offers_none_and_leaves_the_pane_standing()
    {
        AnswerTask(BUSY_TASK);
        Server.Refuse<IProjectService, IReadOnlyList<ProjectSummary>>(service => service.GetActiveProjectsAsync(default), Refusal.UnknownProject);
        Server.Refuse<ITagService, TaskTagChoices>(service => service.GetTaskTagChoicesAsync(default!, default), Refusal.UnknownTask);
        Server.Refuse<IReviewService, ReviewRequestOptions>(service => service.GetRequestOptionsAsync(0, default), Refusal.UnknownTask);
        Server.Refuse<IReviewService, IReadOnlyList<PersonSummary>>(service => service.GetRouteCandidatesAsync(0, 0, default), Refusal.UnknownTask);
        Server.Refuse<IReviewService, IReadOnlyList<PersonSummary>>(service => service.GetHandCandidatesAsync(0, 0, default), Refusal.UnknownTask);
        Server.Refuse<IDecisionRequestService, IReadOnlyList<PersonSummary>>(service => service.GetRouteCandidatesAsync(0, 0, default), Refusal.UnknownTask);
        Server.Refuse<IIntakeService, IReadOnlyList<OriginalChoice>>(service => service.GetOriginalsAsync(0, default), Refusal.UnknownTask);

        IRenderedComponent<TaskPane> pane = ShowPane();

        Assert.Single(pane.FindAll($"#route-review-target-{DELIVERABLE} option"));
        Assert.Single(pane.FindAll($"#hand-review-target-{DELIVERABLE} option"));
        Assert.Single(pane.FindAll($"#route-decision-target-{DECISION} option"));
        pane.Find("#triage-more-button").Click();
        Assert.Single(pane.FindAll("#merge-original option"));
        Assert.Empty(pane.FindAll("#add-home-open, #add-tag-button, .task-pane-body [role=alert]"));
        Assert.Equal(DefaultServerAnswers.SETUP_TASK_DETAIL.Name, pane.Find("#task-name").GetAttribute("value"));
    }

    [Fact]
    public async Task What_the_person_picked_stays_as_they_type_elsewhere_and_as_others_change_the_task()
    {
        AnswerTask(BUSY_TASK);
        IRenderedComponent<TaskPane> pane = ShowPane();
        pane.EditDescription();
        pane.Pick("accept-assignee", 1);
        pane.Find("#add-home-project").Change(DefaultServerAnswers.LAUNCH.ToString());
        pane.Find($"#route-review-target-{DELIVERABLE}").Change("1");
        pane.Find($"#route-decision-target-{DECISION}").Change("1");
        AssertPicksStand();

        pane.Find("#task-description").Input("Rig it");
        AssertPicksStand();

        AnswerTask(BUSY_TASK with { DueDate = new DateOnly(2026, 12, 20) });
        await ChangeElsewhereAsync(pane);
        AssertPicksStand();

        void AssertPicksStand()
        {
            Assert.Contains(DefaultServerAnswers.SARA.Name, pane.Find("#accept-assignee").TextContent);
            Assert.NotEmpty(pane.FindAll("#add-home-section"));
            Assert.Equal("1", pane.Find($"#route-review-target-{DELIVERABLE}").GetAttribute("value"));
            Assert.Equal("1", pane.Find($"#route-decision-target-{DECISION}").GetAttribute("value"));
        }
    }

    [Fact]
    public async Task Someone_picked_to_accept_for_who_can_no_longer_be_assigned_gives_way()
    {
        AnswerTask(BUSY_TASK);
        IRenderedComponent<TaskPane> pane = ShowPane();
        pane.Pick("accept-assignee", 1);

        Server.Answer<ITaskService, IReadOnlyList<PersonSummary>>(service => service.GetAssignableAsync(0, default), [DefaultServerAnswers.OMAR]);
        await ChangeElsewhereAsync(pane);

        Assert.Contains(DefaultServerAnswers.OMAR.Name, pane.Find("#accept-assignee").TextContent);
    }

    [Fact]
    public async Task Picking_who_to_accept_for_still_lets_in_a_Due_date_someone_else_sets()
    {
        AnswerTask(BUSY_TASK);
        IRenderedComponent<TaskPane> pane = ShowPane();
        pane.Pick("accept-assignee", 1);

        AnswerTask(BUSY_TASK with { DueDate = new DateOnly(2026, 12, 20) });
        await ChangeElsewhereAsync(pane);

        Assert.Equal(new DateOnly(2026, 12, 20), pane.FindComponents<DatePicker>().Single(picker => picker.Instance.Id == "accept-due-date").Instance.Value);
        Assert.Contains(DefaultServerAnswers.SARA.Name, pane.Find("#accept-assignee").TextContent);
    }

    [Fact]
    public async Task Closing_the_accept_dialog_drops_what_was_picked_there()
    {
        AnswerTask(BUSY_TASK);
        IRenderedComponent<TaskPane> pane = ShowPane();
        pane.Pick("accept-assignee", 1);

        await pane.Find("#accept-task").TriggerEventAsync("onclose", EventArgs.Empty);

        Assert.Contains(DefaultServerAnswers.OMAR.Name, pane.Find("#accept-assignee").TextContent);
    }

    [Fact]
    public async Task Tags_offered_for_an_earlier_read_of_the_task_are_dropped_when_they_arrive_late()
    {
        AnswerTask(DefaultServerAnswers.SETUP_TASK_DETAIL);
        TaskCompletionSource<TaskTagChoices> late = Server.HoldNext<ITagService, TaskTagChoices>(service => service.GetTaskTagChoicesAsync(default!, default));
        IRenderedComponent<TaskPane> pane = ShowPane();
        Assert.Empty(pane.FindAll("#add-tag-button"));

        await ChangeElsewhereAsync(pane);
        await pane.InvokeAsync(() => late.SetResult(new TaskTagChoices([new TagSummary(99, "Stale", TagColour.Red)], null)));
        await pane.Find("#add-tag-button").ClickAsync();

        Assert.NotEmpty(pane.FindAll("#add-tag-2"));
        Assert.Empty(pane.FindAll("#add-tag-99"));
    }

    [Fact]
    public async Task A_list_reads_its_rights_and_open_subtasks_once_for_each_read_of_the_project_and_the_subtasks_as_their_task_changes()
    {
        ProjectDetail project = DefaultServerAnswers.LAUNCH_DETAIL with
        {
            Sections = [new SectionView(null, null, [new TaskRow(DefaultServerAnswers.SETUP_TASK, "Set up the rig", WorkStatus.ToDo, 2)])],
        };
        IRenderedComponent<ListView> list = Render<ListView>(parameters => parameters.Add(view => view.Detail, project));
        list.Find($"#task-expand-{DefaultServerAnswers.SETUP_TASK}").Click();
        Assert.Equal((1, 2), Reads());

        list.Render(parameters => parameters.Add(view => view.Detail, project));
        Assert.Equal((1, 2), Reads());

        list.Render(parameters => parameters.Add(view => view.Detail, project with { }));
        Assert.Equal((2, 4), Reads());

        await list.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Task, DefaultServerAnswers.SETUP_TASK)));
        Assert.Equal(3, Reads().Subtasks);
        return;

        (int Subtasks, int Rights) Reads() =>
            (Server.CallsTo<ITaskService>(service => service.GetTaskAsync(0, default)).Count, Server.CallsTo<ITaskService>(service => service.GetRowRightsAsync(default!, default)).Count);
    }

    [Fact]
    public void The_Decisions_tab_reads_once_for_each_read_of_the_project()
    {
        ProjectDetail project = DefaultServerAnswers.LAUNCH_DETAIL;
        IRenderedComponent<ProjectDecisionsTab> tab = Render<ProjectDecisionsTab>(parameters => parameters.Add(shown => shown.ProjectId, project.Id).Add(shown => shown.Detail, project));

        tab.Render(parameters => parameters.Add(shown => shown.Detail, project));
        Assert.Single(Reads());

        tab.Render(parameters => parameters.Add(shown => shown.Detail, project with { }));
        Assert.Equal([project.Id, project.Id], Reads().Select(query => query.ProjectId));
        return;

        IReadOnlyList<ProjectDecisionsQuery> Reads() => Server.Sent<IProjectDecisionsService, ProjectDecisionsQuery>(service => service.GetAsync(default!, default));
    }

    private IReadOnlyList<string> SectionReads() => Server.Routes.Where(SECTION_READS.Contains).Order(StringComparer.Ordinal).ToList();

    /// <summary>Answers each read of a task with a new object, as the server does.</summary>
    private void AnswerTask(TaskDetail task) => Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), () => task with
    {
        DecisionRequests = task.DecisionRequests?.Select(decision => decision with { }).ToList(),
    });

    private Task ChangeElsewhereAsync(IRenderedComponent<TaskPane> pane) =>
        pane.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Task, DefaultServerAnswers.SETUP_TASK)));

    private IRenderedComponent<TaskPane> ShowPane() =>
        WaitUntilEditable(Render<TaskPane>(parameters => parameters.Add(pane => pane.TaskId, DefaultServerAnswers.SETUP_TASK)));
}
