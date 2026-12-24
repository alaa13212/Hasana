using System.Diagnostics;
using Hasana.Application.Decisions;
using Hasana.Application.Inbox;
using Hasana.Application.People;
using Hasana.Application.Intake;
using Hasana.Application.Projects;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Inbox;
using Hasana.Domain.People;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

public sealed class MemberLoadAndTriageTargetTests(PostgresContainer postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Triagers_see_each_members_load_across_all_teams_including_private_projects_and_waiting_reviews_uncounted()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartIsolatedAsync(postgres);
        long engineering = await workspace.CreateTeamAsync("Engineering");
        long design = await workspace.CreateTeamAsync("Design");
        TestWorkspace.Member lina = await workspace.AddPersonToAsync("Lina Haddad", (engineering, TeamRole.Lead));
        TestWorkspace.Member omar = await workspace.AddPersonToAsync("Omar Salem", (engineering, TeamRole.Member));
        TestWorkspace.Member sara = await workspace.AddPersonToAsync("Sara Nasser", (design, TeamRole.Lead));
        await workspace.Admin.Teams.SetMemberAsync(new() { TeamId = design, PersonId = omar.Id, Role = TeamRole.Member }, Ct);
        await workspace.AddPersonToAsync("Gus Farouk", (engineering, TeamRole.Guest));

        long engProject = await lina.CreateProjectAsync("Core", engineering);
        long privateDesign = await sara.CreateProjectAsync("Secret", (design, ItemVisibility.Private));
        await sara.Projects.AddMemberAsync(new ProjectMemberForm { ProjectId = privateDesign, PersonId = omar.Id }, Ct);

        long t1 = await lina.QuickAddAsync(engProject, "Overdue task");
        await lina.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = t1, PersonId = omar.Id, DueDate = new DateOnly(2026, 12, 7) }, Ct);

        long t2 = await lina.QuickAddAsync(engProject, "Due this week in review");
        await lina.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = t2, PersonId = omar.Id, DueDate = new DateOnly(2026, 12, 10) }, Ct);
        await omar.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = t2, Deliverables = [new DeliverableForm { ReviewerIds = [lina.Id] }] }, Ct);

        long t3 = await sara.QuickAddAsync(privateDesign, "Private due next week");
        await sara.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = t3, PersonId = omar.Id, DueDate = new DateOnly(2026, 12, 13) }, Ct);

        long t4 = await lina.QuickAddAsync(engProject, "Waiting on Omar review");
        await lina.AssignAsync(t4, lina.Id);
        await lina.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = t4, Deliverables = [new DeliverableForm { ReviewerIds = [omar.Id] }] }, Ct);

        long t5 = await lina.QuickAddAsync(engProject, "Waiting on Omar decision");
        await lina.AssignAsync(t5, lina.Id);
        await lina.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = t5, Question = "Ship it?", DeciderId = omar.Id }, Ct);

        IntakeGroup group = Assert.Single(await workspace.Server.Api<IIntakeService>(lina.Browser).GetIntakeAsync(new IntakeQuery { TeamId = engineering }, Ct));
        Assert.Equal(6, group.MemberCapacity);
        Assert.Equal(["Lina Haddad", "Omar Salem"], group.Members!.Select(member => member.Member.Name));
        MemberLoad omarLoad = group.Members!.Single(member => member.Member.Id == omar.Id);
        Assert.Equal((3, 2, 1, 2), (omarLoad.OpenTasks, omarLoad.DueThisWeek, omarLoad.InReview, omarLoad.ReviewsWaiting));

        IntakeGroup nonTriagerView = Assert.Single(await workspace.Server.Api<IIntakeService>(omar.Browser).GetIntakeAsync(new IntakeQuery { TeamId = engineering }, Ct));
        Assert.Empty(nonTriagerView.Members!);
    }

    [Fact]
    public async Task Intake_items_past_triage_target_are_flagged_live_and_keep_age_across_forwards()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartIsolatedAsync(postgres);
        long art = await workspace.CreateTeamAsync("Art");
        long engineering = await workspace.CreateTeamAsync("Engineering");
        long design = await workspace.CreateTeamAsync("Design");
        TestWorkspace.Member mona = await workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        TestWorkspace.Member lina = await workspace.AddPersonToAsync("Lina Haddad", (engineering, TeamRole.Lead));
        TestWorkspace.Member omar = await workspace.AddPersonToAsync("Omar Salem", (engineering, TeamRole.Member));
        TestWorkspace.Member sara = await workspace.AddPersonToAsync("Sara Nasser", (design, TeamRole.Lead));

        long project = await mona.CreateProjectAsync("Spring", art);
        long task = await mona.QuickAddAsync(project, "Sketch the hero");
        await mona.AssignTeamAsync(task, engineering);

        Assert.False(await IsFlaggedAsync(workspace.Server.Api<IIntakeService>(lina.Browser), new IntakeTargetCheck(engineering, task)));

        workspace.Server.Clock.Advance(TimeSpan.FromDays(4));
        Assert.False(await IsFlaggedAsync(workspace.Server.Api<IIntakeService>(lina.Browser), new IntakeTargetCheck(engineering, task)));

        workspace.Server.Clock.Advance(TimeSpan.FromDays(1));
        Assert.True(await IsFlaggedAsync(workspace.Server.Api<IIntakeService>(lina.Browser), new IntakeTargetCheck(engineering, task)));

        await lina.Teams.ChangePoliciesAsync(new TeamPoliciesForm { TeamId = engineering, TriageTargetWorkingDays = 4 }, Ct);
        Assert.False(await IsFlaggedAsync(workspace.Server.Api<IIntakeService>(lina.Browser), new IntakeTargetCheck(engineering, task)));

        await workspace.Server.Api<IIntakeService>(lina.Browser).ForwardAsync(new SendToTeamForm { TaskId = task, TeamId = design }, Ct);
        Assert.True(await IsFlaggedAsync(workspace.Server.Api<IIntakeService>(sara.Browser), new IntakeTargetCheck(design, task)));

        await sara.Teams.ChangePoliciesAsync(new TeamPoliciesForm { TeamId = design, TriageTargetWorkingDays = 5 }, Ct);
        Assert.False(await IsFlaggedAsync(workspace.Server.Api<IIntakeService>(sara.Browser), new IntakeTargetCheck(design, task)));

        await workspace.Server.Api<IIntakeService>(sara.Browser).ForwardAsync(new SendToTeamForm { TaskId = task, TeamId = engineering }, Ct);
        await lina.AssignAsync(task, omar.Id);
        Assert.Empty(Assert.Single(await workspace.Server.Api<IIntakeService>(lina.Browser).GetIntakeAsync(new IntakeQuery { TeamId = engineering }, Ct)).Tasks);
    }

    [Fact]
    public async Task Crossing_triage_target_sends_one_inbox_reminder_to_leads_and_dispatchers_or_ancestor_lead()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartIsolatedAsync(postgres, IsolatedServer.WebAndWorkers);
        long parent = await workspace.CreateTeamAsync("Product");
        long engineering = await workspace.CreateTeamAsync("Engineering", parent);
        long subteam = await workspace.CreateTeamAsync("Platform", parent);
        TestWorkspace.Member parentLead = await workspace.AddPersonToAsync("Rami Saleh", (parent, TeamRole.Lead));
        TestWorkspace.Member lina = await workspace.AddPersonToAsync("Lina Haddad", (engineering, TeamRole.Lead));
        TestWorkspace.Member dana = await workspace.AddPersonToAsync("Dana Omar", (engineering, TeamRole.Dispatcher));
        TestWorkspace.Member subDispatcher = await workspace.AddPersonToAsync("Tariq Nabil", (subteam, TeamRole.Dispatcher));

        long project = await parentLead.CreateProjectAsync("Core", parent);
        long taskWithOwnLeaders = await parentLead.QuickAddAsync(project, "Own leaders task");
        await parentLead.AssignTeamAsync(taskWithOwnLeaders, engineering);
        long taskWithoutOwnLeaders = await parentLead.QuickAddAsync(project, "Subteam task");
        await parentLead.AssignTeamAsync(taskWithoutOwnLeaders, subteam);

        workspace.Server.Clock.Advance(TimeSpan.FromDays(5));

        await WaitForNoticeAsync(workspace.Server.Api<IInboxService>(lina.Browser), taskWithOwnLeaders);
        await WaitForNoticeAsync(workspace.Server.Api<IInboxService>(dana.Browser), taskWithOwnLeaders);
        await WaitForNoticeAsync(workspace.Server.Api<IInboxService>(subDispatcher.Browser), taskWithoutOwnLeaders);
        await WaitForNoticeAsync(workspace.Server.Api<IInboxService>(parentLead.Browser), taskWithoutOwnLeaders);

        workspace.Server.Clock.Advance(TimeSpan.FromDays(2));
        await Task.Delay(TimeSpan.FromMilliseconds(200), TimeProvider.System, Ct);

        IReadOnlyList<InboxItemView> linaItems = await workspace.Server.Api<IInboxService>(lina.Browser).GetItemsAsync(InboxQueue.TeamIntake, Ct);
        InboxItemView passed = Assert.Single(linaItems, item => item.TaskId == taskWithOwnLeaders && item.Kind == NoticeKind.TriageTargetPassed);
        Assert.Equal(new ActorSummary(null, "Hasana", ActorKind.Hasana), passed.Actor);
        IReadOnlyList<InboxItemView> parentItems = await workspace.Server.Api<IInboxService>(parentLead.Browser).GetItemsAsync(InboxQueue.TeamIntake, Ct);
        Assert.Single(parentItems, item => item.TaskId == taskWithoutOwnLeaders && item.Kind == NoticeKind.TriageTargetPassed);
        Assert.DoesNotContain(parentItems, item => item.TaskId == taskWithOwnLeaders && item.Kind == NoticeKind.TriageTargetPassed);
    }

    [Fact]
    public async Task Closing_and_reopening_an_intake_task_starts_a_fresh_triage_target_spell()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartIsolatedAsync(postgres, IsolatedServer.WebAndWorkers);
        long engineering = await workspace.CreateTeamAsync("Engineering");
        TestWorkspace.Member lina = await workspace.AddPersonToAsync("Lina Haddad", (engineering, TeamRole.Lead));
        long project = await lina.CreateProjectAsync("Core", engineering);

        long completedTask = await lina.QuickAddAsync(project, "Closed by status");
        long declinedTask = await lina.QuickAddAsync(project, "Declined task");
        long originalTask = await lina.QuickAddAsync(project, "Original task");
        long mergedTask = await lina.QuickAddAsync(project, "Merged task");
        await lina.AssignTeamAsync(completedTask, engineering);
        await lina.AssignTeamAsync(declinedTask, engineering);
        await lina.AssignTeamAsync(mergedTask, engineering);

        workspace.Server.Clock.Advance(TimeSpan.FromDays(5));
        await WaitForNoticeAsync(workspace.Server.Api<IInboxService>(lina.Browser), completedTask);

        IIntakeService intake = workspace.Server.Api<IIntakeService>(lina.Browser);
        Assert.True(await IsFlaggedAsync(intake, new IntakeTargetCheck(engineering, completedTask)));
        Assert.True(await IsFlaggedAsync(intake, new IntakeTargetCheck(engineering, declinedTask)));
        Assert.True(await IsFlaggedAsync(intake, new IntakeTargetCheck(engineering, mergedTask)));

        await lina.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = completedTask, Status = WorkStatus.Done }, Ct);
        await intake.DeclineAsync(new DeclineForm { TaskId = declinedTask, Reason = "Not needed" }, Ct);
        await intake.MergeAsync(new MergeDuplicateForm { TaskId = mergedTask, OriginalId = originalTask }, Ct);

        await lina.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = completedTask, Status = WorkStatus.ToDo }, Ct);
        await lina.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = declinedTask, Status = WorkStatus.ToDo }, Ct);
        await lina.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = mergedTask, Status = WorkStatus.ToDo }, Ct);

        Assert.False(await IsFlaggedAsync(intake, new IntakeTargetCheck(engineering, completedTask)));
        Assert.False(await IsFlaggedAsync(intake, new IntakeTargetCheck(engineering, declinedTask)));
        Assert.False(await IsFlaggedAsync(intake, new IntakeTargetCheck(engineering, mergedTask)));

        workspace.Server.Clock.Advance(TimeSpan.FromDays(5));
        Assert.True(await IsFlaggedAsync(intake, new IntakeTargetCheck(engineering, completedTask)));

        await WaitForNoticeAsync(workspace.Server.Api<IInboxService>(lina.Browser), new NoticeCheck(completedTask, 2));
    }

    private static async Task<bool> IsFlaggedAsync(IIntakeService intake, IntakeTargetCheck target) =>
        Assert.Single(Assert.Single(await intake.GetIntakeAsync(new IntakeQuery { TeamId = target.TeamId }, Ct)).Tasks, row => row.Id == target.TaskId)
            .IsPastTriageTarget;

    private static async Task WaitForNoticeAsync(IInboxService inbox, long taskId) =>
        await WaitForNoticeAsync(inbox, new NoticeCheck(taskId));

    private static async Task WaitForNoticeAsync(IInboxService inbox, NoticeCheck target)
    {
        Stopwatch elapsed = Stopwatch.StartNew();
        while (elapsed.Elapsed < TimeSpan.FromSeconds(15))
        {
            IReadOnlyList<InboxItemView> items = await inbox.GetItemsAsync(InboxQueue.TeamIntake, Ct);
            if (items.Count(item => item.TaskId == target.TaskId && item.Kind == NoticeKind.TriageTargetPassed) >= target.ExpectedCount)
                return;

            await Task.Delay(TimeSpan.FromMilliseconds(50), TimeProvider.System, Ct);
        }

        Assert.Fail($"Expected {target.ExpectedCount} triage-target reminder(s) for task {target.TaskId} in Inbox.");
    }

    private readonly record struct IntakeTargetCheck(long TeamId, long TaskId);

    private readonly record struct NoticeCheck(long TaskId, int ExpectedCount = 1);
}
