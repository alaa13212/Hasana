using Hasana.Application.Activity;
using Hasana.Application.Decisions;
using Hasana.Application.Deletion;
using Hasana.Application.Inbox;
using Hasana.Application.Likes;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Reviews;
using Hasana.Application.Rules;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Import;
using Hasana.Domain.Inbox;
using Hasana.Domain.Jobs;
using Hasana.Domain.Likes;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.Rules;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

/// <summary>What starts a project's Rules, what they do and what they leave alone.</summary>
[Collection<OrganisationTests>]
public sealed class RuleRunTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ArtTeamCast _cast = null!;
    private RuleCast _rules = null!;
    private long _doing;
    private long _finished;

    public async ValueTask InitializeAsync()
    {
        (_cast, _rules) = await RuleCast.StartWithWorkersAsync(postgres);
        _doing = await _rules.AddSectionAsync("Doing");
        _finished = await _rules.AddSectionAsync("Finished");
    }

    public async ValueTask DisposeAsync() => await _cast.DisposeAsync();

    [Fact]
    public async Task A_task_made_straight_into_a_section_starts_the_rules_for_both_in_list_order()
    {
        await _rules.MakeAsync(("On arrival", RuleCast.Added), RuleCast.Set(WorkStatus.InProgress));
        await _rules.MakeAsync(("On Doing", RuleCast.MovedTo(_doing)), RuleCast.Set(WorkStatus.Done));
        await _rules.MakeAsync(("On Finished", RuleCast.MovedTo(_finished)), RuleCast.Set(WorkStatus.ToDo));

        long made = await _cast.Mona.QuickAddAsync(new QuickAddForm { ProjectId = _cast.ProjectId, SectionId = _doing, Name = "Sketch" });
        long loose = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Loose");

        Assert.Equal((WorkStatus.Done, "Doing"), await _rules.OutcomeAsync(made));
        Assert.Equal((WorkStatus.InProgress, null), await _rules.OutcomeAsync(loose));
        Assert.Equal(["On Doing", "On arrival"], (await ByRulesAsync(made)).Select(entry => entry.Actor.Name));
    }

    [Fact]
    public async Task A_task_added_from_another_project_and_a_subtask_added_to_the_project_itself_start_rules_and_a_plain_subtask_does_not()
    {
        long other = await _cast.Mona.CreateProjectAsync("Ideas", _cast.ArtId);
        await _rules.MakeAsync(("On arrival", RuleCast.Added), RuleCast.MoveTo(_doing));
        await _rules.MakeAsync(("On start", RuleCast.Gets(WorkStatus.InProgress)), RuleCast.MoveTo(_finished));
        long parent = await _cast.Mona.QuickAddAsync(other, "From elsewhere");
        long inherited = await AddSubtaskAsync(parent);
        long subtask = await AddSubtaskAsync(await _cast.Mona.QuickAddAsync(other, "Staying there"));
        await SetAsync(parent, WorkStatus.InProgress);
        Assert.Equal(0, await _rules.CountWaitingAsync());

        await AddHomeAsync(parent);
        Assert.Equal((WorkStatus.InProgress, "Doing"), await _rules.OutcomeAsync(parent));
        await SetAsync(inherited, WorkStatus.InProgress);
        await SetAsync(subtask, WorkStatus.InProgress);
        Assert.Equal(0, await _rules.CountWaitingAsync());

        await AddHomeAsync(subtask);
        Assert.Equal((WorkStatus.InProgress, "Doing"), await _rules.OutcomeAsync(subtask));
        await SetAsync(subtask, WorkStatus.ToDo);
        await SetAsync(subtask, WorkStatus.InProgress);
        Assert.Equal((WorkStatus.InProgress, "Finished"), await _rules.OutcomeAsync(subtask));
    }

    [Fact]
    public async Task A_like_given_or_taken_back_starts_no_rule()
    {
        long task = await _cast.Mona.QuickAddAsync(new QuickAddForm { ProjectId = _cast.ProjectId, SectionId = _doing, Name = "Sketch" });
        await _rules.MakeAsync(("On arrival", RuleCast.Added), RuleCast.Set(WorkStatus.InProgress));
        await _rules.MakeAsync(("On any section", RuleCast.MovedAnywhere), RuleCast.Set(WorkStatus.InProgress));
        await _rules.MakeAsync(("On any status", RuleCast.Gets(null)), RuleCast.MoveTo(_finished));
        ILikeService likes = _cast.Workspace.Server.Api<ILikeService>(_cast.Mona.Browser);

        foreach (bool isLiked in new[] { true, false })
        {
            await likes.SetLikeAsync(new LikeForm { Kind = LikedKind.Task, ItemId = task, IsLiked = isLiked }, Ct);
            Assert.Equal(0, await _rules.CountWaitingAsync());
        }

        Assert.Equal((WorkStatus.ToDo, "Doing"), await _rules.OutcomeAsync(task));
        await SetAsync(task, WorkStatus.InProgress);
        Assert.Equal((WorkStatus.InProgress, "Finished"), await _rules.OutcomeAsync(task));
    }

    [Fact]
    public async Task Any_section_starts_on_every_move_to_one_and_never_on_a_move_out_of_all_or_within_one()
    {
        await _rules.MakeAsync(("On any", RuleCast.MovedAnywhere), RuleCast.Set(WorkStatus.InProgress));
        long task = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Sketch");
        long neighbour = await _cast.Mona.QuickAddAsync(new QuickAddForm { ProjectId = _cast.ProjectId, SectionId = _doing, Name = "Ink" });
        await _rules.RunAsync();

        await _rules.MoveAsync(task, _doing);
        Assert.Equal((WorkStatus.InProgress, "Doing"), await _rules.OutcomeAsync(task));

        await SetAsync(task, WorkStatus.ToDo);
        await _cast.Mona.Homes.MoveTaskAsync(new MoveTaskForm { TaskId = task, ProjectId = _cast.ProjectId, SectionId = _doing, NeighbourId = neighbour }, Ct);
        await _rules.MoveAsync(task, null);
        Assert.Equal((WorkStatus.ToDo, null), await _rules.OutcomeAsync(task));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(WorkStatus.Approved, true)]
    [InlineData(WorkStatus.Done, false)]
    public async Task An_approval_starts_the_rules_for_any_status_for_Approved_and_for_any_completed_one(WorkStatus? status, bool isStarted)
    {
        await _rules.MakeAsync(("On status", RuleCast.Gets(status)), RuleCast.MoveTo(_doing));
        long task = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Sketch");
        long completed = await _rules.MakeAsync(("On completed", RuleCast.Completed), RuleCast.MoveTo(_finished));

        await _cast.Workspace.ApproveAsync(task, (_cast.Mona, _cast.Sami));
        Assert.Equal((WorkStatus.Approved, "Finished"), await _rules.OutcomeAsync(task));
        Assert.Equal(isStarted, (await ByRulesAsync(task)).Any(entry => entry.Actor.Name == "On status"));

        await _rules.Of(_cast.Mona).DeleteRuleAsync(completed, Ct);
    }

    [Fact]
    public async Task A_rejection_starts_the_rules_for_any_completed_status_and_none_changes_the_review()
    {
        await _rules.MakeAsync(("On completed", RuleCast.Completed), RuleCast.Set(WorkStatus.ToDo), RuleCast.MoveTo(_finished));
        long task = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Sketch");
        await _cast.Mona.RequestApprovalAsync(task, _cast.Sami);
        await VerdictAsync(task, Verdict.Reject);

        await SetAsync(task, WorkStatus.Rejected);

        Assert.Equal((WorkStatus.Rejected, "Finished"), await _rules.OutcomeAsync(task));
    }

    [Fact]
    public async Task A_rule_leaves_reviews_and_open_decisions_as_they_are_and_still_does_its_other_actions()
    {
        long inReview = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "In review");
        await _cast.Mona.RequestApprovalAsync(inReview, _cast.Sami);
        long sentBack = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Sent back");
        await _cast.Mona.RequestApprovalAsync(sentBack, _cast.Sami);
        await VerdictAsync(sentBack, Verdict.RequestChanges);
        long rejected = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Rejected");
        await _cast.Mona.RequestApprovalAsync(rejected, _cast.Sami);
        await VerdictAsync(rejected, Verdict.Reject);
        long approved = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Approved");
        await _cast.Workspace.ApproveAsync(approved, (_cast.Mona, _cast.Sami));
        long optional = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Optional review");
        await _cast.Sami.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = _cast.ProjectId, ShouldCompleteOnApproval = false }, Ct);
        await _cast.Mona.Reviews.RequestApprovalAsync(new RequestApprovalForm
        {
            TaskId = optional,
            Deliverables = [new DeliverableForm { Name = "Sketch", ReviewerIds = [_cast.Sami.Id] }, new DeliverableForm { Name = "Poster", ReviewerIds = [_cast.Sami.Id], IsOptional = true }],
        }, Ct);
        await VerdictAsync(optional, Verdict.Approve);
        long awaiting = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Awaiting decision");
        await _cast.Mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = awaiting, DeciderId = _cast.Sami.Id, Question = "Which hero?" }, Ct);
        (long Task, WorkStatus Status)[] standing =
        [
            (inReview, WorkStatus.InReview), (sentBack, WorkStatus.ChangesRequested), (rejected, WorkStatus.ReviewRejected), (approved, WorkStatus.Approved),
            (optional, WorkStatus.InProgress), (awaiting, WorkStatus.AwaitingDecision),
        ];
        await _rules.MakeAsync(("Restart", RuleCast.MovedTo(_doing)), RuleCast.Set(WorkStatus.InProgress), RuleCast.Set(WorkStatus.Done), RuleCast.Set(WorkStatus.ToDo), RuleCast.MoveTo(_finished));

        foreach ((long task, WorkStatus status) in standing)
        {
            await _rules.MoveAsync(task, _doing);
            Assert.Equal((status, "Finished"), await _rules.OutcomeAsync(task));
        }

        long poster = (await _cast.Sami.Tasks.GetTaskAsync(optional, Ct)).Review!.Deliverables.Single(deliverable => deliverable.Name == "Poster").Id;
        await _cast.Sami.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = optional, DeliverableId = poster, Round = 1, Verdict = Verdict.Approve }, Ct);
        Assert.True(Assert.Single((await _cast.Mona.Tasks.GetTaskAsync(awaiting, Ct)).DecisionRequests!).IsOpen);
    }

    [Fact]
    public async Task A_rule_completes_a_blocked_task_and_keeps_the_dependency()
    {
        long blocking = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "First");
        long blocked = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Then");
        await _cast.Workspace.Server.Api<IDependencyService>(_cast.Mona.Browser).SetDependencyAsync(new DependencyForm { TaskId = blocked, OtherTaskId = blocking }, Ct);
        await _rules.MakeAsync(("Start", RuleCast.MovedTo(_doing)), RuleCast.Set(WorkStatus.InProgress));
        await _rules.MakeAsync(("Complete", RuleCast.MovedTo(_finished)), RuleCast.Set(WorkStatus.Done));

        await _rules.MoveAsync(blocked, _doing);
        Assert.Equal((WorkStatus.InProgress, "Doing"), await _rules.OutcomeAsync(blocked));
        await _rules.MoveAsync(blocked, _finished);

        Assert.Equal((WorkStatus.Done, "Finished"), await _rules.OutcomeAsync(blocked));
        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        Assert.True(await db.Dependencies.AnyAsync(Ct));
    }

    [Fact]
    public async Task The_owning_project_s_rules_run_first_and_the_last_to_set_a_thing_wins()
    {
        long other = await _cast.Mona.CreateProjectAsync("Ideas", _cast.ArtId);
        long task = await _cast.Mona.QuickAddAsync(other, "Shared");
        await AddHomeAsync(task);
        await _rules.MakeAsync(("Listing", RuleCast.Gets(WorkStatus.InProgress)), RuleCast.Set(WorkStatus.Done));
        await _rules.MakeAsync(_cast.Mona, new RuleForm { Holder = RuleHolder.OfProject(other), Name = "Owning", Trigger = RuleCast.Gets(WorkStatus.InProgress), Actions = [RuleCast.Set(WorkStatus.ToDo)] });

        await SetAsync(task, WorkStatus.InProgress);

        Assert.Equal((WorkStatus.Done, null), await _rules.OutcomeAsync(task));
        Assert.Equal(["Listing", "Owning"], (await ByRulesAsync(task)).Select(entry => entry.Actor.Name));
    }

    [Fact]
    public async Task A_rule_s_change_starts_no_rule()
    {
        await _rules.MakeAsync(("There", RuleCast.MovedTo(_doing)), RuleCast.MoveTo(_finished));
        await _rules.MakeAsync(("And back", RuleCast.MovedTo(_finished)), RuleCast.MoveTo(_doing));
        await _rules.MakeAsync(("Itself", RuleCast.MovedAnywhere), RuleCast.Set(WorkStatus.InProgress));
        await _rules.MakeAsync(("By status", RuleCast.Gets(null)), RuleCast.Set(WorkStatus.Done));
        long task = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Sketch");

        await _rules.MoveAsync(task, _doing);

        Assert.Equal((WorkStatus.InProgress, "Finished"), await _rules.OutcomeAsync(task));
        Assert.Equal(2, (await ByRulesAsync(task)).Count);
    }

    [Fact]
    public async Task A_rule_completing_a_repeating_task_makes_the_next_copy_which_starts_none()
    {
        await _rules.MakeAsync(("Complete", RuleCast.MovedTo(_finished)), RuleCast.Set(WorkStatus.Done));
        long task = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Water the plants");
        await _rules.MakeAsync(("On arrival", RuleCast.Added), RuleCast.Set(WorkStatus.InProgress));
        await _cast.Sami.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(task, new DateOnly(2027, 1, 14)), Ct);
        await _cast.Sami.Tasks.ChangeRepeatAsync(new RepeatForm { TaskId = task, Kind = RepeatKind.Monthly }, Ct);

        await _rules.MoveAsync(task, _finished);
        Assert.Equal((WorkStatus.Done, "Finished"), await _rules.OutcomeAsync(task));
        long copy = await NewestTaskAsync();
        Assert.NotEqual(task, copy);
        Assert.Equal((WorkStatus.ToDo, "Finished"), await _rules.OutcomeAsync(copy));
        ActivityView creation = Assert.Single(await _rules.HistoryAsync(_cast.Mona, copy), entry => entry.Kind == ActivityKind.CreatedByRepeat);
        Assert.Equal((new ActorSummary(_cast.Mona.Id, "Mona Al-Saud", ActorKind.Person), null), (creation.Actor, creation.SetOffBy));

        await SetAsync(copy, WorkStatus.Done);
        Assert.Equal(WorkStatus.InProgress, (await _rules.OutcomeAsync(await NewestTaskAsync())).Status);
    }

    [Fact]
    public async Task A_new_rule_a_switched_off_one_and_a_deleted_one_change_nothing()
    {
        long before = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Before");
        long off = await _rules.MakeAsync(("Off", RuleCast.Added), RuleCast.MoveTo(_doing));
        long deleted = await _rules.MakeAsync(("Deleted", RuleCast.Added), RuleCast.MoveTo(_doing));
        Assert.Equal((WorkStatus.ToDo, null), await _rules.OutcomeAsync(before));

        await _rules.Of(_cast.Mona).SetOnAsync(new RuleSwitchForm { RuleId = off }, Ct);
        await _rules.Of(_cast.Mona).DeleteRuleAsync(deleted, Ct);

        Assert.Equal((WorkStatus.ToDo, null), await _rules.OutcomeAsync(await _cast.Mona.QuickAddAsync(_cast.ProjectId, "After")));
    }

    [Fact]
    public async Task Rules_pause_while_the_project_is_completed_and_run_while_it_is_archived()
    {
        await _rules.MakeAsync(("On arrival", RuleCast.Added), RuleCast.MoveTo(_doing));
        await _cast.Workspace.Server.Api<IStatusUpdateService>(_cast.Mona.Browser).PostAsync(new NewStatusUpdateForm { ProjectId = _cast.ProjectId, Value = StatusUpdateValue.Complete, Title = "Shipped" }, Ct);
        await _cast.Mona.Projects.SetCompletedAsync(new ProjectCompletionForm { ProjectId = _cast.ProjectId, IsCompleted = true }, Ct);
        Assert.True((await _rules.Of(_cast.Mona).GetRulesAsync(_cast.ProjectId, Ct)).IsPaused);
        Assert.Null((await _rules.OutcomeAsync(await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Late"))).Section);

        await _cast.Mona.Projects.SetCompletedAsync(new ProjectCompletionForm { ProjectId = _cast.ProjectId }, Ct);
        await _cast.Mona.Projects.SetArchivedAsync(new ProjectArchiveForm { ProjectId = _cast.ProjectId, IsArchived = true }, Ct);
        Assert.Equal("Doing", (await _rules.OutcomeAsync(await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Again"))).Section);
    }

    [Fact]
    public async Task History_names_the_rule_and_who_set_it_off_to_readers_of_its_project_and_says_only_a_rule_to_others()
    {
        long secret = await _cast.Mona.CreateProjectAsync("Secret launch", (_cast.ArtId, ItemVisibility.Private));
        long rule = await _rules.MakeAsync(_cast.Mona, new RuleForm { Holder = RuleHolder.OfProject(secret), Name = "Start the secret", Trigger = RuleCast.Added, Actions = [RuleCast.Set(WorkStatus.InProgress)] });
        long task = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Sketch");
        await _cast.Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = task, ProjectId = secret }, Ct);
        await _rules.RunAsync();

        ActivityView known = Assert.Single(await _rules.HistoryAsync(_cast.Mona, task), entry => entry.Kind == ActivityKind.StatusChanged);
        ActivityView hidden = Assert.Single(await _rules.HistoryAsync(_cast.Omar, task), entry => entry.Kind == ActivityKind.StatusChanged);
        Assert.Equal(new ActorSummary(null, "Start the secret", ActorKind.Rule) { Path = $"/projects/{secret}/rules/{rule}" }, known.Actor);
        Assert.Equal(new ActorSummary(_cast.Mona.Id, "Mona Al-Saud", ActorKind.Person), known.SetOffBy);
        Assert.Equal(new ActorSummary(null, string.Empty, ActorKind.Rule) { IsNamed = false }, hidden.Actor);
        Assert.Null(hidden.SetOffBy);

        await _rules.Of(_cast.Mona).DeleteRuleAsync(rule, Ct);
        ActivityView kept = Assert.Single(await _rules.HistoryAsync(_cast.Mona, task), entry => entry.Kind == ActivityKind.StatusChanged);
        Assert.Equal(new ActorSummary(null, "Start the secret", ActorKind.Rule), kept.Actor);
    }

    [Fact]
    public async Task A_milestone_a_rule_reaches_is_recorded_as_the_rule_s_and_hides_a_private_one()
    {
        long secret = await _cast.Mona.CreateProjectAsync("Secret launch", (_cast.ArtId, ItemVisibility.Private));
        await _rules.MakeAsync(_cast.Mona, new RuleForm { Holder = RuleHolder.OfProject(secret), Name = "Finish the secret", Trigger = RuleCast.Added, Actions = [RuleCast.Set(WorkStatus.Done)] });
        long task = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Launch");
        await _cast.Mona.Tasks.SetMilestoneAsync(new MilestoneForm { TaskId = task, IsMilestone = true }, Ct);

        await _cast.Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = task, ProjectId = secret }, Ct);
        await _rules.RunAsync();

        Assert.Equal("Finish the secret", (await ReachedAsync(_cast.Mona)).Actor.Name);
        Assert.Equal(new ActorSummary(null, string.Empty, ActorKind.Rule) { IsNamed = false }, (await ReachedAsync(_cast.Omar)).Actor);
    }

    [Fact]
    public async Task Undoing_what_a_person_did_keeps_what_the_rule_did_and_starts_none()
    {
        await _rules.MakeAsync(("File it", RuleCast.Gets(WorkStatus.Done)), RuleCast.MoveTo(_finished));
        await _rules.MakeAsync(("Reopened", RuleCast.Gets(WorkStatus.ToDo)), RuleCast.MoveTo(_doing));
        long task = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Sketch");
        StatusChangeResult done = await SetAsync(task, WorkStatus.Done);
        await _rules.RunAsync();

        await _cast.Mona.Undo.UndoAsync(done.UndoToken!.Value, Ct);

        Assert.Equal(0, await _rules.CountWaitingAsync());
        Assert.Equal((WorkStatus.ToDo, "Finished"), await _rules.OutcomeAsync(task));
    }

    [Fact]
    public async Task Agents_and_other_actors_that_are_no_person_start_rules()
    {
        await _rules.MakeAsync(("On completed", RuleCast.Completed), RuleCast.MoveTo(_finished));
        long byAgent = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "By the agent");
        long byGitHub = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "By GitHub");
        AgentClientCalls.Connected connected = await _cast.Workspace.Server.Agents.ConnectAsync(_cast.Mona.Browser);
        await using McpClient agent = await _cast.Workspace.Server.Agents.OpenMcpAsync(connected.AccessToken);

        await agent.CallOkAsync("set_completed", new { taskId = byAgent, isCompleted = true });
        await ActAsync(new SystemActor(ActorKind.GitHub, new WorkspaceStanding(false, new Dictionary<long, TeamRole> { [_cast.ArtId] = TeamRole.Member })),
            services => services.GetRequiredService<ITaskService>().SetStatusAsync(new TaskStatusForm { TaskId = byGitHub, Status = WorkStatus.Done }, Ct));

        Assert.Equal((WorkStatus.Done, "Finished"), await _rules.OutcomeAsync(byAgent));
        Assert.Equal((WorkStatus.Done, "Finished"), await _rules.OutcomeAsync(byGitHub));
        Assert.Equal(ActorKind.Agent, Assert.Single(await ByRulesAsync(byAgent)).SetOffBy!.Kind);
        Assert.Equal("GitHub", Assert.Single(await ByRulesAsync(byGitHub)).SetOffBy!.Name);
    }

    [Fact]
    public async Task A_day_that_comes_runs_the_rule_with_nobody_behind_it_and_an_assignment_runs_one_for_whoever_made_it()
    {
        long task = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Sketch");
        await _rules.MakeAsync(("Given", new RuleTriggerForm { Kind = RuleTriggerKind.AssignedToPerson }), RuleCast.MoveTo(_doing));
        await _rules.MakeAsync(("Due", RuleCast.Comes(RuleDate.Due, RuleDay.ON_THE_DATE)), RuleCast.MoveTo(_finished));
        await _cast.Sami.AssignAsync(task, _cast.Mona.Id);
        Assert.Equal((WorkStatus.ToDo, "Doing"), await _rules.OutcomeAsync(task));

        await _cast.Sami.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(task, new DateOnly(2026, 12, 8)), Ct);
        await _cast.Workspace.Server.RunCheckAsync<RuleDateWorker>();

        Assert.Equal((WorkStatus.ToDo, "Finished"), await _rules.OutcomeAsync(task));
        Assert.Equal([("Due", ActorKind.Hasana), ("Given", ActorKind.Person)], (await ByRulesAsync(task)).Select(entry => (entry.Actor.Name, entry.SetOffBy!.Kind)));
    }

    [Fact]
    public async Task Imports_and_restores_start_none()
    {
        long other = await _cast.Mona.CreateProjectAsync("Ideas", _cast.ArtId);
        long imported = await _cast.Mona.QuickAddAsync(other, "Imported");
        long restored = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Restored");
        await _rules.MakeAsync(("On arrival", RuleCast.Added), RuleCast.MoveTo(_doing));
        await _rules.MakeAsync(("On status", RuleCast.Gets(null)), RuleCast.MoveTo(_doing));
        ImportLoad load = new() { StartedById = _cast.Workspace.Admin.Id, StartedAt = _cast.Workspace.Server.Clock.GetUtcNow() };
        await using (HasanaDbContext db = _cast.Workspace.OpenDatabase())
        {
            db.ImportLoads.Add(load);
            await db.SaveChangesAsync(Ct);
        }

        await ActAsync(SystemActor.GITHUB, services => services.GetRequiredService<IImportedWork>()
            .AddAsync(new ImportAddition(load.Id, [new TaskHome { TaskId = imported, ProjectId = _cast.ProjectId, Position = 1 }]), Ct));
        await _cast.Workspace.Server.Api<IDeletionService>(_cast.Mona.Browser).DeleteTaskAsync(restored, Ct);
        await _cast.Workspace.Server.Api<IDeletionService>(_cast.Workspace.Admin.Browser).RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Task, Id = restored }, Ct);

        Assert.Equal((WorkStatus.ToDo, null), await _rules.OutcomeAsync(imported));
        Assert.Equal((WorkStatus.ToDo, null), await _rules.OutcomeAsync(restored));
    }

    [Fact]
    public async Task An_action_whose_section_was_removed_is_skipped_and_a_trigger_whose_section_was_removed_never_starts()
    {
        await _rules.MakeAsync(("Half", RuleCast.Added), RuleCast.MoveTo(_doing), RuleCast.Set(WorkStatus.InProgress));
        await _rules.MakeAsync(("None", RuleCast.MovedTo(_doing)), RuleCast.Set(WorkStatus.Done));
        await _cast.Mona.Projects.RemoveSectionAsync(new RemoveSectionForm { OwnerId = _cast.ProjectId, SectionId = _doing }, Ct);

        long task = await _cast.Mona.QuickAddAsync(new QuickAddForm { ProjectId = _cast.ProjectId, SectionId = _finished, Name = "Sketch" });

        Assert.Equal((WorkStatus.InProgress, "Finished"), await _rules.OutcomeAsync(task));
    }

    [Fact]
    public async Task The_Inbox_says_which_rule_did_it()
    {
        long blocking = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "First");
        long blocked = await _cast.Mona.QuickAddOwnAsync(_cast.ProjectId, "Then");
        await _cast.Workspace.Server.Api<IDependencyService>(_cast.Mona.Browser).SetDependencyAsync(new DependencyForm { TaskId = blocked, OtherTaskId = blocking }, Ct);
        await _rules.MakeAsync(("Complete", RuleCast.MovedTo(_finished)), RuleCast.Set(WorkStatus.Done));

        await _rules.MoveAsync(blocking, _finished);
        await _rules.RunAsync();

        InboxItemView told = Assert.Single(await _cast.Workspace.Server.Api<IInboxService>(_cast.Mona.Browser).GetItemsAsync(InboxQueue.WaitingOnOthers, Ct), item => item.Kind == NoticeKind.BlockingTaskCompleted);
        Assert.Equal("Complete", told.Actor.Name);
        Assert.Contains("The rule “\u2068Complete\u2069”", told.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_run_that_fails_goes_on_after_the_actions_it_finished_and_keeps_what_a_person_changed_meanwhile()
    {
        await _rules.MakeAsync(("Close", RuleCast.Added), RuleCast.Set(WorkStatus.InProgress), RuleCast.Set(WorkStatus.Done));
        await _rules.MakeAsync(("File it", RuleCast.Added), RuleCast.MoveTo(_finished));
        long untouched;
        long reopened;
        await using (await FailingWrites.OfMovesAsync(_cast))
        {
            untouched = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Untouched");
            reopened = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Reopened");
            await _rules.RunUntilFailedAsync(2);
            await SetAsync(reopened, WorkStatus.InProgress);
        }

        Assert.Equal((WorkStatus.Done, "Finished"), await _rules.OutcomeAsync(untouched));
        Assert.Equal((WorkStatus.InProgress, "Finished"), await _rules.OutcomeAsync(reopened));
        Assert.Equal(["File it", "Close", "Close"], (await ByRulesAsync(untouched)).Select(entry => entry.Actor.Name));
        Assert.Equal(3, (await ByRulesAsync(reopened)).Count);
    }

    [Fact]
    public async Task A_run_stopped_after_its_first_action_does_only_the_rest()
    {
        await _rules.MakeAsync(("File and close", RuleCast.Added), RuleCast.Set(WorkStatus.InProgress), RuleCast.MoveTo(_finished), RuleCast.Set(WorkStatus.Done));
        long task;
        await using (await FailingWrites.OfMovesAsync(_cast))
        {
            task = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Sketch");
            await _rules.RunUntilFailedAsync(1);
            Assert.Equal(WorkStatus.InProgress, (await _cast.Mona.Tasks.GetTaskAsync(task, Ct)).Status);
        }

        Assert.Equal((WorkStatus.Done, "Finished"), await _rules.OutcomeAsync(task));
        Assert.Equal([ActivityKind.StatusChanged, ActivityKind.HomeMoved, ActivityKind.StatusChanged], (await ByRulesAsync(task)).Select(entry => entry.Kind));
    }

    [Fact]
    public async Task A_finished_run_that_is_taken_up_again_changes_nothing()
    {
        await _rules.MakeAsync(("On arrival", RuleCast.Added), RuleCast.Set(WorkStatus.InProgress));
        Job job;
        long task;
        await using (HasanaDbContext db = _cast.Workspace.OpenDatabase())
        {
            await using (await FailingWrites.OfMovesAsync(_cast))
            {
                await _rules.MakeAsync(("File it", RuleCast.Added), RuleCast.MoveTo(_finished));
                task = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Sketch");
                await _rules.RunUntilFailedAsync(1);
                job = await db.Jobs.AsNoTracking().SingleAsync(item => item.Type == typeof(RunRules).FullName, Ct);
            }

            await _rules.RunAsync();
            Assert.False(await db.RuleProgress.AnyAsync(Ct));
            await SetAsync(task, WorkStatus.ToDo);
            db.Jobs.Add(new Job { Type = job.Type, Payload = job.Payload, RunAt = _cast.Workspace.Server.Clock.GetUtcNow() });
            await db.SaveChangesAsync(Ct);
        }

        Assert.Equal((WorkStatus.ToDo, "Finished"), await _rules.OutcomeAsync(task));
    }

    [Fact]
    public async Task A_change_saved_just_before_the_server_stopped_starts_its_rules_once_another_runs()
    {
        await using ArtTeamCast cast = await ArtTeamCast.StartAsync(postgres);
        RuleCast rules = new(cast);
        await rules.MakeAsync(("On arrival", RuleCast.Added), RuleCast.Set(WorkStatus.InProgress));
        long task = await cast.Mona.QuickAddAsync(cast.ProjectId, "Sketch");
        Assert.Equal((1, WorkStatus.ToDo), (await rules.CountWaitingAsync(), (await cast.Mona.Tasks.GetTaskAsync(task, Ct)).Status));

        HasanaSession next = cast.Workspace.AddServer(HasanaServer.AllInOne);
        next.Clock.SetUtcNow(cast.Workspace.Server.Clock.GetUtcNow());
        await next.StartWorkersAsync();
        await CodeWaits.UntilAsync(async () => await rules.CountWaitingAsync() == 0);

        Assert.Equal((WorkStatus.InProgress, null), await rules.OutcomeAsync(task));
    }

    private Task<StatusChangeResult> SetAsync(long taskId, WorkStatus status) => _cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = taskId, Status = status }, Ct);

    private Task<long> AddSubtaskAsync(long parentId) => _cast.Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = parentId, Name = "Part" }, Ct);

    private Task AddHomeAsync(long taskId) => _cast.Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = taskId, ProjectId = _cast.ProjectId }, Ct);

    private async Task VerdictAsync(long taskId, Verdict verdict) =>
        await _cast.Sami.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = taskId, DeliverableId = await _cast.Sami.FirstDeliverableIdAsync(taskId), Round = 1, Verdict = verdict, Comment = "Look again" }, Ct);

    /// <summary>What Rules did to the task, newest first.</summary>
    private async Task<IReadOnlyList<ActivityView>> ByRulesAsync(long taskId) => (await _rules.HistoryAsync(_cast.Mona, taskId)).Where(entry => entry.Actor.Kind == ActorKind.Rule).ToList();

    private async Task<ProjectActivityView> ReachedAsync(TestWorkspace.Member reader) =>
        Assert.Single(await _cast.Workspace.Server.Api<IProjectOverviewService>(reader.Browser).GetActivityAsync(_cast.ProjectId, Ct), entry => entry.Kind == ProjectActivityKind.MilestoneReached);

    private async Task<long> NewestTaskAsync()
    {
        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        return await db.Tasks.MaxAsync(task => task.Id, Ct);
    }

    private async Task ActAsync(SystemActor actor, Func<IServiceProvider, Task> change)
    {
        await using AsyncServiceScope scope = _cast.Workspace.Server.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<IChangeActor>().ActAs(actor);
        await change(scope.ServiceProvider);
    }
}
